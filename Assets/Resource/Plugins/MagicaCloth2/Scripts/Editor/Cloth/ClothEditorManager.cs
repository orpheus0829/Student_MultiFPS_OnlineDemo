// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.Compilation;
using UnityEditor.PackageManager;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MagicaCloth2
{
    [InitializeOnLoad]
    public class ClothEditorManager
    {
        class ClothInfo
        {
            public ResultCode result = ResultCode.Empty;
            public bool building;
            public GizmoType gizmoType;
            public ClothBehaviour component;
            public int componentHash;
            public VirtualMeshContainer editMeshContainer;
            public int nextBuildHash;
            public int importCount;
            public ClothInitSerializeData editInitSerializeData;
        }

        static Dictionary<int, ClothInfo> editClothDict = new Dictionary<int, ClothInfo>();

        static List<int> destroyList = new List<int>();
        static List<ClothInfo> drawList = new List<ClothInfo>();
        static CancellationTokenSource cancelToken = new CancellationTokenSource();

        static bool isValid = false;

        static internal Action OnEditMeshBuildComplete;

        static ClothEditorManager()
        {
            Develop.DebugLog($"ClothEditorManager Initialize!");

            Dispose();

            CompilationPipeline.compilationStarted -= OnStartCompile;
            CompilationPipeline.compilationStarted += OnStartCompile;

            SceneView.duringSceneGui -= OnSceneGUI;
            SceneView.duringSceneGui += OnSceneGUI;

            PrefabStage.prefabStageClosing -= OnPrefabStageClosing;
            PrefabStage.prefabStageClosing += OnPrefabStageClosing;

            Undo.undoRedoPerformed -= OnUndoRedoPerformed;
            Undo.undoRedoPerformed += OnUndoRedoPerformed;

            isValid = true;
        }

        [InitializeOnLoadMethod]
        static void PlayModeStateChange()
        {
            EditorApplication.playModeStateChanged += (mode) =>
            {
                Develop.DebugLog($"PlayModeStateChanged:{mode}");

                if (mode == UnityEditor.PlayModeStateChange.ExitingEditMode || mode == UnityEditor.PlayModeStateChange.ExitingPlayMode)
                {
                    Dispose();
                    isValid = false;
                }
                if (mode == UnityEditor.PlayModeStateChange.EnteredEditMode || mode == UnityEditor.PlayModeStateChange.EnteredPlayMode)
                {
                    isValid = true;
                }
            };
        }

        static void OnStartCompile(object obj)
        {
            Develop.DebugLog($"start compile.");
            Dispose();
            isValid = false;
        }

        [PostProcessBuildAttribute(1)]
        static void OnPostprocessBuild(BuildTarget target, string pathToBuiltProject)
        {
            Develop.DebugLog($"build compile.");
            isValid = true;
        }

        static void OnPrefabStageClosing(PrefabStage pstage)
        {
            ForceUpdateAllComponents();
        }

        static void OnUndoRedoPerformed()
        {
            ForceUpdateAllComponents();
        }

        static bool IsActive(GizmoType gizmoType)
        {
            return gizmoType.HasFlag(GizmoType.Active);
        }

        static bool IsActiveOrSelected(GizmoType gizmoType)
        {
            return IsActive(gizmoType) || gizmoType.HasFlag(GizmoType.Selected);
        }

        static bool IsSelectionHierarchy(GizmoType gizmoType)
        {
            return IsActiveOrSelected(gizmoType) || gizmoType.HasFlag(GizmoType.InSelectionHierarchy);
        }

        public static void RegisterComponent(ClothBehaviour component, GizmoType gizmoType, bool forceUpdate = false)
        {
            if (isValid == false)
                return;
            if (component == null)
                return;

            if (ClothPainter.IsPainting())
                return;

            int id = component.GetInstanceID();
            MagicaCloth cloth = component as MagicaCloth;


#if true
#if UNITY_6000_3_OR_NEWER
            if (Selection.Contains(component.gameObject.GetEntityId()))
#else
            if (Selection.Contains(component.gameObject.GetInstanceID()))
#endif
                gizmoType |= GizmoType.Selected;
            else
                gizmoType &= ~GizmoType.Selected;
#endif

            if (cloth && cloth.GizmoSerializeData.IsAlways())
                gizmoType = GizmoType.Active;

            if (cloth && cloth.GizmoSerializeData.clothDebugSettings.enable && cloth.GizmoSerializeData.clothDebugSettings.collider && IsSelectionHierarchy(gizmoType))
            {
                foreach (var col in cloth.SerializeData.colliderCollisionConstraint.colliderList)
                {
                    RegisterComponent(col, gizmoType);
                }
            }

            lock (editClothDict)
            {
                if (editClothDict.ContainsKey(id) == false)
                {
                    var info = new ClothInfo();
                    info.building = false;
                    info.result = ResultCode.Empty;
                    info.component = component;
                    info.editMeshContainer = null;
                    info.gizmoType = gizmoType;
                    info.componentHash = 0;
                    info.nextBuildHash = 0;
                    info.importCount = 1;
                    editClothDict.Add(id, info);
                }
                else
                {
                    editClothDict[id].gizmoType |= gizmoType;
                }
            }

            if (cloth && EditorApplication.isPlaying == false)
            {
                int hash = component.GetMagicaHashCode();

                lock (editClothDict)
                {
                    if (editClothDict.ContainsKey(id))
                    {
                        var info = editClothDict[id];

                        hash *= (info.importCount + 1);

                        if (info.componentHash != hash || forceUpdate)
                        {
                            if (info.building)
                            {
                                info.nextBuildHash = hash;
                            }
                            else
                            {
                                info.componentHash = hash;
                                info.nextBuildHash = 0;

                                if (cloth.isActiveAndEnabled || forceUpdate)
                                {
                                    info.building = true;
                                    var _ = CreateOrUpdateEditMesh(id, cloth, cancelToken.Token);
                                }
                            }
                        }
                    }
                }
            }
        }

        public static VirtualMeshContainer GetEditMeshContainer(ClothBehaviour comp)
        {
            if (isValid == false)
                return null;
            if (comp == null)
                return null;
            int id = comp.GetInstanceID();
            VirtualMeshContainer cmesh = null;
            lock (editClothDict)
            {
                cmesh = editClothDict.ContainsKey(id) ? editClothDict[id].editMeshContainer : null;
            }
            return cmesh;
        }

        public static ResultCode GetResultCode(ClothBehaviour comp)
        {
            if (comp == null)
                return ResultCode.Empty;
            int id = comp.GetInstanceID();
            lock (editClothDict)
            {
                if (editClothDict.ContainsKey(id))
                    return editClothDict[id].result;
                else
                    return ResultCode.Empty;
            }
        }

        static void Dispose()
        {
            cancelToken.Cancel();
            cancelToken.Dispose();
            cancelToken = new CancellationTokenSource();

            destroyList.Clear();
            drawList.Clear();
            lock (editClothDict)
            {
                foreach (var info in editClothDict.Values)
                {
                    info?.editMeshContainer?.Dispose();
                }
                editClothDict.Clear();
            }
        }

        static void DestroyCheck()
        {
            lock (editClothDict)
            {
                destroyList.Clear();
                foreach (var kv in editClothDict)
                {
                    if (kv.Value.component == null)
                    {
                        destroyList.Add(kv.Key);
                    }
                }
                foreach (var id in destroyList)
                {
                    editClothDict[id].editMeshContainer?.Dispose();
                    editClothDict.Remove(id);
                }
                destroyList.Clear();
            }
        }

        public static void UpdateFromAssetImport(string[] importedAssets)
        {
            if (importedAssets == null || importedAssets.Length == 0)
                return;

            var importedAssetSet = new HashSet<string>(importedAssets);

            var updateDict = new Dictionary<ClothBehaviour, GizmoType>();
            lock (editClothDict)
            {
                foreach (var cinfo in editClothDict.Values)
                {
                    var cloth = cinfo.component as MagicaCloth;
                    if (cloth)
                    {
                        bool update = false;
                        var sdata = cloth.SerializeData;

                        if (sdata.clothType == ClothProcess.ClothType.MeshCloth)
                        {
                            foreach (var ren in sdata.sourceRenderers)
                            {
                                if (ren && importedAssetSet.Contains(AssetDatabase.GetAssetPath(ren)))
                                    update = true;
                            }
                        }

                        if (sdata.clothType == ClothProcess.ClothType.MeshCloth && sdata.paintMode != ClothSerializeData.PaintMode.Manual)
                        {
                            foreach (var map in sdata.paintMaps)
                            {
                                if (map && importedAssetSet.Contains(AssetDatabase.GetAssetPath(map)))
                                    update = true;
                            }
                        }

                        if (update)
                        {
                            cinfo.importCount++;
                            updateDict.Add(cinfo.component, cinfo.gizmoType);
                        }
                    }
                }
            }

            foreach (var kv in updateDict)
            {
                RegisterComponent(kv.Key, kv.Value);
            }
        }

        static void ForceUpdateAllComponents()
        {
            lock (editClothDict)
            {
                foreach (var cinfo in editClothDict.Values)
                {
                    var cloth = cinfo.component as MagicaCloth;
                    if (cloth)
                    {
                        cinfo.importCount++;
                    }
                }
            }
        }

        static async Task CreateOrUpdateEditMesh(int id, MagicaCloth cloth, CancellationToken ct)
        {
            Develop.DebugLog($"Create and update edit meshes: {cloth.name}");
            var sdata = cloth.SerializeData;
            var sdata2 = cloth.GetSerializeData2();
            var setupList = new List<RenderSetupData>();
            VirtualMeshContainer editMeshContainer = null;
            ClothInitSerializeData editInitSerializeData = new ClothInitSerializeData();
            ResultCode result = new ResultCode();

            try
            {
                if (cloth == null || isValid == false)
                {
                    result.SetError(Define.Result.CreateCloth_InvalidCloth);
                    throw new MagicaClothProcessingException();
                }
                var statusResult = cloth.Process.GenerateStatusCheck();
                result.Merge(statusResult);
                if (statusResult.IsError())
                {
                    throw new MagicaClothProcessingException();
                }

                if (sdata.IsValid() == false)
                {
                    result.SetResult(sdata.VerificationResult);
                    throw new MagicaClothProcessingException();
                }

                if (sdata.clothType == ClothProcess.ClothType.MeshCloth)
                {
                    foreach (var ren in sdata.sourceRenderers)
                    {
                        if (ren)
                        {
                            var setup = new RenderSetupData(null, ren);
                            result.Merge(setup.result);
                            if (setup.IsFaild())
                            {
                                setup.Dispose();
                                throw new MagicaClothProcessingException();
                            }
                            setupList.Add(setup);
                        }
                        else
                        {
                            result.SetError(Define.Result.CreateCloth_NoRenderer);
                            throw new MagicaClothProcessingException();
                        }
                    }
                }
                else if (sdata.clothType == ClothProcess.ClothType.BoneCloth)
                {
                    var setup = new RenderSetupData(null, RenderSetupData.SetupType.BoneCloth, cloth.ClothTransform, sdata.rootBones, null, sdata.connectionMode, cloth.name);
                    setupList.Add(setup);
                }
                else if (sdata.clothType == ClothProcess.ClothType.BoneSpring)
                {
                    var setup = new RenderSetupData(null, RenderSetupData.SetupType.BoneSpring, cloth.ClothTransform, sdata.rootBones, sdata.colliderCollisionConstraint.collisionBones, RenderSetupData.BoneConnectionMode.Line, cloth.name);
                    setupList.Add(setup);
                }

                if (setupList.Count == 0)
                {
                    result.SetError(Define.Result.CreateCloth_InvalidSetupList);
                    throw new MagicaClothProcessingException();
                }

                var clothTransformRecord = new TransformRecord(cloth.ClothTransform, read: true);

                var normalAdjustmentTransformRecored = new TransformRecord(
                    sdata.normalAlignmentSetting.adjustmentTransform ?
                    sdata.normalAlignmentSetting.adjustmentTransform :
                    cloth.ClothTransform, read: true
                    );

                editInitSerializeData.Serialize(
                    sdata,
                    clothTransformRecord,
                    normalAdjustmentTransformRecored,
                    setupList
                    );

                var paintMapDataList = new List<ClothProcess.PaintMapData>();
                bool usePaintMap = false;
                if (sdata.clothType == ClothProcess.ClothType.MeshCloth && sdata.paintMode != ClothSerializeData.PaintMode.Manual)
                {
                    var ret = cloth.Process.GeneratePaintMapDataList(paintMapDataList);
                    if (ret.IsError())
                    {
                        result.Merge(ret);
                        throw new MagicaClothProcessingException();
                    }
                    if (paintMapDataList.Count != setupList.Count)
                    {
                        result.SetError(Define.Result.CreateCloth_PaintMapCountMismatch);
                        throw new MagicaClothProcessingException();
                    }
                    usePaintMap = true;
                }

                ct.ThrowIfCancellationRequested();
                var editMesh = new VirtualMesh("EditMesh");
                editMeshContainer = new VirtualMeshContainer(editMesh);
                if (sdata.clothType == ClothProcess.ClothType.MeshCloth)
                {
                    editMesh.SetTransform(cloth.ClothTransform);
                }
                editMesh.result.SetProcess();

                SelectionData selectionData = usePaintMap ? new SelectionData() : sdata2.selectionData.Clone();

                await Task.Run(() =>
                {
                    try
                    {
                        ct.ThrowIfCancellationRequested();
                        if (sdata.clothType == ClothProcess.ClothType.MeshCloth)
                        {
                            for (int i = 0; i < setupList.Count; i++)
                            {
                                var setup = setupList[i];

                                using var renderMesh = new VirtualMesh($"[{setup.name}]");
                                renderMesh.result.SetProcess();

                                renderMesh.ImportFrom(setup, sdata.GetUvChannel());
                                if (renderMesh.IsError)
                                    continue;
                                renderMesh.result.SetSuccess();

                                if (usePaintMap)
                                {
                                    var ret = cloth.Process.GenerateSelectionDataFromPaintMap(clothTransformRecord, renderMesh, paintMapDataList[i], out SelectionData renderSelectionData);
                                    if (ret.IsError())
                                    {
                                        result.Merge(ret);
                                        throw new MagicaClothProcessingException();
                                    }

                                    selectionData.Merge(renderSelectionData);
                                }

                                editMesh.AddMesh(renderMesh);
                            }

                            if (editMesh.VertexCount > 1 && sdata.reductionSetting.IsEnabled)
                            {
                                editMesh.Reduction(sdata.reductionSetting, ct);
                                if (editMesh.IsError)
                                {
                                    result.Merge(editMesh.result);
                                    throw new MagicaClothProcessingException();
                                }

                            }
                        }
                        else if (sdata.clothType == ClothProcess.ClothType.BoneCloth || sdata.clothType == ClothProcess.ClothType.BoneSpring)
                        {
                            editMesh.ImportFrom(setupList[0], 0);
                            if (editMesh.IsError)
                            {
                                result.Merge(editMesh.result);
                                throw new MagicaClothProcessingException();
                            }
                        }

                        if (editMesh.joinIndices.IsCreated == false)
                        {
                            editMesh.joinIndices = new Unity.Collections.NativeArray<int>(editMesh.VertexCount, Unity.Collections.Allocator.Persistent);
                            JobUtility.SerialNumberRun(editMesh.joinIndices, editMesh.VertexCount);
                        }

                        ct.ThrowIfCancellationRequested();
                        editMesh.Optimization();
                        if (editMesh.IsError)
                        {
                            result.Merge(editMesh.result);
                            throw new MagicaClothProcessingException();
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (MagicaClothProcessingException)
                    {
                        throw;
                    }
                    catch (Exception exception)
                    {
                        Debug.LogException(exception);
                        result.SetError(Define.Result.CreateCloth_Exception);
                        throw;
                    }
                }, ct);

                ct.ThrowIfCancellationRequested();
                if (cloth == null || isValid == false)
                {
                    result.SetError(Define.Result.CreateCloth_InvalidCloth);
                    throw new MagicaClothProcessingException();
                }
                if (usePaintMap == false)
                {
                    if (sdata2.selectionData == null || sdata2.selectionData.IsValid() == false || sdata2.selectionData.userEdit == false)
                    {
                        selectionData = CreateAutoSelectionData(cloth, sdata, editMesh);

                        sdata2.selectionData = selectionData;
                    }
                }

                await Task.Run(() =>
                {
                    try
                    {
                        ct.ThrowIfCancellationRequested();
                        if (selectionData.IsValid())
                        {
                            editMesh.ApplySelectionAttribute(selectionData);
                        }

                        ct.ThrowIfCancellationRequested();
                        editMesh.ConvertProxyMesh(cloth.SerializeData, null, null, normalAdjustmentTransformRecored);
                        if (editMesh.IsError)
                        {
                            result.Merge(editMesh.result);
                            throw new MagicaClothProcessingException();
                        }

#if false
                    ct.ThrowIfCancellationRequested();
                    editMesh.CreateAngleCalcLocalRotation(sdata.normalCalculation, sdata.normalCalculationCenter);
                    if (editMesh.IsError)
                        throw new InvalidOperationException();
#endif

                        ct.ThrowIfCancellationRequested();
                        editMesh.result.SetSuccess();
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (MagicaClothProcessingException)
                    {
                        throw;
                    }
                    catch (Exception exception)
                    {
                        Debug.LogException(exception);
                        result.SetError(Define.Result.CreateCloth_Exception);
                        throw;
                    }
                }, ct);

                ct.ThrowIfCancellationRequested();
                if (cloth == null || isValid == false)
                {
                    throw new OperationCanceledException();
                }

                Develop.DebugLog($"(FINAL PROXY) {editMesh}");
                result.SetSuccess();
            }
            catch (MagicaClothProcessingException)
            {
                if (result.IsNone()) result.SetError(Define.Result.CreateCloth_UnknownError);
                result.DebugLog();
            }
            catch (OperationCanceledException)
            {
                Develop.DebugLog($"Editor mesh build canceled!");
                result.SetCancel();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                result.SetError(Define.Result.CreateCloth_Exception);
            }
            finally
            {
                if (isValid)
                {
                    lock (editClothDict)
                    {
                        if (editClothDict.ContainsKey(id))
                        {
                            var info = editClothDict[id];
                            info.building = false;
                            info.result = result;
                            info.editMeshContainer?.Dispose();
                            if (result.IsSuccess())
                            {
                                info.editMeshContainer = editMeshContainer;
                                editMeshContainer = null;
                                info.editInitSerializeData = editInitSerializeData;
                                Develop.DebugLog($"Registration Complete : {cloth.name}");

                                ApplyInitData(cloth, global: false);
                            }
                            else
                            {
                                info.editMeshContainer = null;
                                info.editInitSerializeData = null;
                            }
                        }
                    }
                }

                foreach (var setup in setupList)
                {
                    setup?.Dispose();
                }
                editMeshContainer?.Dispose();


                if (isValid)
                {
                    lock (editClothDict)
                    {
                        if (editClothDict.ContainsKey(id))
                        {
                            var info = editClothDict[id];
                            info.building = false;

                            if (info.nextBuildHash != 0 && cloth)
                            {
                                if (info.nextBuildHash == info.componentHash)
                                {
                                    info.nextBuildHash = 0;
                                }
                                else
                                {
                                    info.componentHash = info.nextBuildHash;
                                    info.nextBuildHash = 0;
                                    info.building = true;
                                    info.result.Clear();

                                    var _ = CreateOrUpdateEditMesh(id, cloth, ct);
                                }
                            }
                        }
                    }
                }

                SceneView.RepaintAll();

                OnEditMeshBuildComplete?.Invoke();
            }
        }

        public static void ApplyInitData(MagicaCloth cloth, bool global)
        {
            if (cloth == null)
                return;
            int id = cloth.GetInstanceID();
            if (editClothDict.ContainsKey(id) == false)
                return;

            var info = editClothDict[id];
            if (info.editInitSerializeData == null)
                return;

            var sdata2 = cloth.GetSerializeData2();
            int oldLocalHash = sdata2.initData?.localHash ?? 0;
            bool change = oldLocalHash != info.editInitSerializeData.localHash;
            if (global && change == false)
            {
                int oldGlobalHash = sdata2.initData?.globalHash ?? 0;
                change = oldGlobalHash != info.editInitSerializeData.globalHash;
            }
            if (change == false)
                return;

            sdata2.initData = info.editInitSerializeData;
            EditorUtility.SetDirty(cloth);
            Develop.DebugLog($"* Apply initData. [{cloth.name}]");
        }

        public static void ApplySelectionData(MagicaCloth cloth, SelectionData selectionData)
        {
            if (cloth == null || selectionData == null || selectionData.IsValid() == false)
                return;

            if (cloth.GetSerializeData2().selectionData != null && cloth.GetSerializeData2().selectionData.Compare(selectionData))
                return;

            Undo.RecordObject(cloth, "Paint");

            cloth.GetSerializeData2().selectionData = selectionData;

            EditorUtility.SetDirty(cloth);
        }


        public static SelectionData CreateAutoSelectionData(MagicaCloth cloth, ClothSerializeData sdata, VirtualMesh emesh)
        {
            var selectionData = new SelectionData(emesh, float4x4.identity);
            int cnt = selectionData.Count;
            if (cnt == 0)
                return selectionData;

            if (sdata.clothType == ClothProcess.ClothType.BoneCloth || sdata.clothType == ClothProcess.ClothType.BoneSpring)
            {
                selectionData.Fill(VertexAttribute.Move);

                var connectionMode = sdata.clothType == ClothProcess.ClothType.BoneSpring ? RenderSetupData.BoneConnectionMode.Line : sdata.connectionMode;
                var setupType = sdata.clothType == ClothProcess.ClothType.BoneSpring ? RenderSetupData.SetupType.BoneSpring : RenderSetupData.SetupType.BoneCloth;
                using var setup = new RenderSetupData(null, setupType, cloth.ClothTransform, sdata.rootBones, null, connectionMode, cloth.name);
                foreach (int id in setup.rootTransformIdList)
                {
                    int rootIndex = setup.GetTransformIndexFromId(id);
                    selectionData.attributes[rootIndex] = VertexAttribute.Fixed;
                }
            }
            else
            {
                selectionData.Fill(VertexAttribute.Invalid);
            }

            return selectionData;
        }

        static void OnSceneGUI(SceneView sceneView)
        {
            if (isValid == false)
                return;

            DestroyCheck();

            if (Event.current.type == EventType.Repaint)
            {

                drawList.Clear();
                bool isPainting = ClothPainter.IsPainting();
                bool isPlaying = EditorApplication.isPlaying;
                sceneView.camera.transform.GetPositionAndRotation(out var camPos, out Quaternion camRot);

                lock (editClothDict)
                {
                    foreach (var info in editClothDict.Values)
                    {
                        if (info == null || info.component == null)
                            continue;

                        if (info.component.isActiveAndEnabled == false)
                            continue;

                        if (info.component.IsGizmoVisible == false)
                            continue;

                        if (isPainting)
                            continue;

                        bool selected = IsActiveOrSelected(info.gizmoType);
                        float dist = Vector3.Distance(camPos, info.component.transform.position);

                        if (info.component is ColliderComponent)
                        {
                            if (IsSelectionHierarchy(info.gizmoType) == false)
                                continue;
                            if (selected == false && dist >= 20.0f)
                                continue;

                            GizmoUtility.DrawCollider(info.component as ColliderComponent, camRot, selected);
                        }
                        else if (info.component is MagicaCloth)
                        {
                            if (IsActiveOrSelected(info.gizmoType) == false)
                                continue;

                            var cloth = info.component as MagicaCloth;

                            if (cloth.GizmoSerializeData.clothDebugSettings.enable)
                            {
                                if (isPlaying)
                                    ClothEditorUtility.DrawClothRuntime(cloth.Process, cloth.GizmoSerializeData.clothDebugSettings, selected);
                                else
                                    ClothEditorUtility.DrawClothEditor(info.editMeshContainer, cloth.GizmoSerializeData.clothDebugSettings, cloth.SerializeData, selected, false, false);
                            }

#if MC2_DEBUG
                            if (cloth.GizmoSerializeData.proxyDebugSettings.enable)
                            {
                                if (isPlaying)
                                    VirtualMeshEditorUtility.DrawRuntimeGizmos(cloth.Process, false, cloth.Process.ProxyMeshContainer, cloth.GizmoSerializeData.proxyDebugSettings, selected, true);
                                else
                                    VirtualMeshEditorUtility.DrawGizmos(info.editMeshContainer, cloth.GizmoSerializeData.proxyDebugSettings, selected, true);
                            }

                            if (cloth.GizmoSerializeData.mappingDebugSettings.enable)
                            {
                                if (isPlaying)
                                {
                                    var renderMeshInfo = cloth.Process.GetRenderMeshInfo(cloth.GizmoSerializeData.debugMappingIndex);
                                    if (renderMeshInfo != null && renderMeshInfo.renderMeshContainer != null)
                                        VirtualMeshEditorUtility.DrawRuntimeGizmos(cloth.Process, true, renderMeshInfo.renderMeshContainer, cloth.GizmoSerializeData.mappingDebugSettings, selected, true);
                                }
                            }
#endif
                        }
                        else if (info.component is MagicaWindZone)
                        {
                            GizmoUtility.DrawWindZone(info.component as MagicaWindZone, camRot, selected);
                        }
                    }

                    foreach (var info in editClothDict.Values)
                    {
                        if (info != null)
                        {
                            info.gizmoType = 0;
                            if (info.component)
                                info.component.IsGizmoVisible = false;
                        }
                    }
                }
            }
        }

        public static async Task InformationLog(StringBuilder allsb)
        {
            StringBuilder sb = new StringBuilder();

            sb.AppendLine($"========== System Info ==========");
            sb.AppendLine($"Unity Version:{Application.unityVersion}");
            sb.AppendLine($"MagicaCloth Version:{AboutMenu.MagicaClothVersion}");
            sb.AppendLine($"PlayMode:{Application.isPlaying}");
            sb.AppendLine($"CPU Type:{SystemInfo.processorType}");
            sb.AppendLine($"CPU Freq:{SystemInfo.processorFrequency}");
            sb.AppendLine($"CPU Core:{SystemInfo.processorCount}");
            sb.AppendLine($"Device Type:{SystemInfo.deviceType}");
            sb.AppendLine($"OS:{SystemInfo.operatingSystem}");
            sb.AppendLine($"OS Family:{SystemInfo.operatingSystemFamily}");

            sb.AppendLine($"<< Install Packages >>");
            var listRequest = Client.List(true, false);
            int timeout = 5000;
            while (listRequest.IsCompleted == false && timeout > 0)
            {
                await Task.Delay(50);
                timeout -= 50;
            }
            if (listRequest.IsCompleted)
            {
                if (listRequest.Status == StatusCode.Success)
                {
                    foreach (var package in listRequest.Result)
                    {
                        sb.AppendLine($"{package.name} : {package.version}");
                    }
                }
                else
                {
                    sb.AppendLine($"Package request error!");
                    Debug.LogWarning($"Package request error!");
                }
            }
            else
            {
                sb.AppendLine($"Package request timeout!");
                Debug.LogWarning($"Package request timeout!");
            }
            sb.AppendLine();

            Debug.Log(sb.ToString());
            allsb.Append(sb);
        }
    }
}
