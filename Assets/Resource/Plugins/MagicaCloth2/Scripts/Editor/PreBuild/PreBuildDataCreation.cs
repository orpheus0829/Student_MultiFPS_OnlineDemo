// Magica Cloth 2.
// Copyright (c) 2024 MagicaSoft.
// https://magicasoft.jp
using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;

namespace MagicaCloth2
{
    public static class PreBuildDataCreation
    {
        public static ResultCode CreatePreBuildData(MagicaCloth cloth, bool useNewSaveDialog = true)
        {
            var sdata = cloth.SerializeData;
            var preBuildData = cloth.GetSerializeData2().preBuildData;
            string buildId = preBuildData.buildId;

            if (string.IsNullOrEmpty(buildId))
            {
                buildId = PreBuildSerializeData.GenerateBuildID();
            }

            if (preBuildData.preBuildScriptableObject == null && useNewSaveDialog)
            {
                string assetName = $"MagicaPreBuild_{buildId}";

                const string StateKey = "MagicaCloth2_PreBuild_Folder";
                string path = SessionState.GetString(StateKey, "Assets/");

                string assetPath = EditorUtility.SaveFilePanelInProject("Saving MagicaCloth pre-build data", assetName, "asset", "MagicaCloth pre-build data name", path);
                if (string.IsNullOrEmpty(assetPath))
                    return new ResultCode(Define.Result.Cancel);

                SessionState.SetString(StateKey, System.IO.Path.GetDirectoryName(assetPath));

                var sobj = ScriptableObject.CreateInstance<PreBuildScriptableObject>();
                AssetDatabase.CreateAsset(sobj, assetPath);
                AssetDatabase.Refresh();

                preBuildData.preBuildScriptableObject = sobj;
            }

            var preBuildScriptableObject = preBuildData.preBuildScriptableObject;
            if (preBuildScriptableObject == null)
                return new ResultCode(Define.Result.PreBuild_InvalidPreBuildData);

            var sharePreBuildData = new SharePreBuildData();
            var uniquePreBuildData = new UniquePreBuildData();
            if (sdata.IsValid())
            {
                MakePreBuildData(cloth, buildId, sharePreBuildData, uniquePreBuildData);
            }
            else
            {
                sharePreBuildData.buildResult.SetError(Define.Result.PreBuildData_InvalidClothData);
            }

            preBuildData.buildId = buildId;
            preBuildScriptableObject.AddPreBuildData(sharePreBuildData);
            preBuildData.uniquePreBuildData = uniquePreBuildData;

            EditorUtility.SetDirty(preBuildScriptableObject);
            EditorUtility.SetDirty(cloth);
            AssetDatabase.Refresh();

            return sharePreBuildData.buildResult;
        }

        static void MakePreBuildData(MagicaCloth cloth, string buildId, SharePreBuildData sharePreBuildData, UniquePreBuildData uniquePreBuildData)
        {

            sharePreBuildData.version = Define.System.LatestPreBuildVersion;
            sharePreBuildData.buildId = buildId;
            sharePreBuildData.buildResult.SetProcess();
            uniquePreBuildData.version = Define.System.LatestPreBuildVersion;
            uniquePreBuildData.buildResult.SetProcess();

            var setupDataList = new List<RenderSetupData>();
            VirtualMesh proxyMesh = null;
            var renderMeshList = new List<VirtualMesh>();

            try
            {
                var sdata = cloth.SerializeData;
                var sdata2 = cloth.GetSerializeData2();
                var clothType = sdata.clothType;

                if (sdata.IsValid() == false)
                {
                    sharePreBuildData.buildResult.SetResult(sdata.VerificationResult);
                    throw new MagicaClothProcessingException();
                }

                var clothTransformRecord = new TransformRecord(cloth.ClothTransform, read: true);

                var normalAdjustmentTransformRecord = new TransformRecord(
                    sdata.normalAlignmentSetting.adjustmentTransform ?
                    sdata.normalAlignmentSetting.adjustmentTransform :
                    cloth.ClothTransform, read: true);

                if (clothType == ClothProcess.ClothType.MeshCloth)
                {
                    foreach (var ren in sdata.sourceRenderers)
                    {
                        if (ren)
                        {
                            var setupData = new RenderSetupData(null, ren);
                            if (setupData.IsFaild())
                            {
                                sharePreBuildData.buildResult.Merge(setupData.result);
                                throw new MagicaClothProcessingException();
                            }
                            setupDataList.Add(setupData);

                            sharePreBuildData.renderSetupDataList.Add(setupData.ShareSerialize());
                            uniquePreBuildData.renderSetupDataList.Add(setupData.UniqueSerialize());
                        }
                    }
                }
                else if (clothType == ClothProcess.ClothType.BoneCloth || clothType == ClothProcess.ClothType.BoneSpring)
                {
                    var setupData = new RenderSetupData(
                        null,
                        clothType == ClothProcess.ClothType.BoneCloth ? RenderSetupData.SetupType.BoneCloth : RenderSetupData.SetupType.BoneSpring,
                        clothTransformRecord.transform,
                        sdata.rootBones,
                        clothType == ClothProcess.ClothType.BoneCloth ? null : sdata.colliderCollisionConstraint.collisionBones,
                        clothType == ClothProcess.ClothType.BoneCloth ? sdata.connectionMode : RenderSetupData.BoneConnectionMode.Line,
                        cloth.name
                        );
                    if (setupData.IsFaild())
                    {
                        sharePreBuildData.buildResult.Merge(setupData.result);
                        throw new MagicaClothProcessingException();
                    }
                    setupDataList.Add(setupData);
                }

                List<TransformRecord> customSkinningBoneRecords = new List<TransformRecord>();
                int bcnt = sdata.customSkinningSetting.skinningBones.Count;
                for (int i = 0; i < bcnt; i++)
                {
                    customSkinningBoneRecords.Add(new TransformRecord(sdata.customSkinningSetting.skinningBones[i], read: true));
                }

                bool usePaintMap = false;
                var paintMapDataList = new List<ClothProcess.PaintMapData>();
                if (clothType == ClothProcess.ClothType.MeshCloth && sdata.paintMode != ClothSerializeData.PaintMode.Manual)
                {
                    var ret = cloth.Process.GeneratePaintMapDataList(paintMapDataList);
                    Develop.DebugLog($"Generate paint map data list. {ret.GetResultString()}");
                    if (ret.IsError())
                    {
                        sharePreBuildData.buildResult.Merge(ret);
                        throw new MagicaClothProcessingException();
                    }
                    if (paintMapDataList.Count != setupDataList.Count)
                    {
                        sharePreBuildData.buildResult.SetError(Define.Result.CreateCloth_PaintMapCountMismatch);
                        throw new MagicaClothProcessingException();
                    }
                    usePaintMap = true;
                }

                SelectionData selectionData = usePaintMap ? new SelectionData() : sdata2.selectionData.Clone();
                bool isValidSelection = selectionData?.IsValid() ?? false;

                proxyMesh = new VirtualMesh("Proxy");
                proxyMesh.result.SetProcess();
                if (clothType == ClothProcess.ClothType.MeshCloth)
                {

                    proxyMesh.SetTransform(clothTransformRecord);

                    if (setupDataList.Count == 0)
                    {
                        sharePreBuildData.buildResult.SetError(Define.Result.ClothProcess_InvalidRenderHandleList);
                        throw new MagicaClothProcessingException();
                    }

                    for (int i = 0; i < setupDataList.Count; i++)
                    {
                        VirtualMesh renderMesh = null;
                        try
                        {
                            var renderSetupData = setupDataList[i];
                            renderMesh = new VirtualMesh($"[{renderSetupData.name}]");
                            renderMesh.result.SetProcess();

                            renderMesh.ImportFrom(renderSetupData, sdata.GetUvChannel());
                            if (renderMesh.IsError)
                            {
                                sharePreBuildData.buildResult.Merge(renderMesh.result);
                                throw new MagicaClothProcessingException();
                            }
                            Develop.DebugLog($"(IMPORT) {renderMesh}");

                            SelectionData renderSelectionData = selectionData;
                            if (usePaintMap)
                            {
                                var ret = cloth.Process.GenerateSelectionDataFromPaintMap(clothTransformRecord, renderMesh, paintMapDataList[i], out renderSelectionData);
                                Develop.DebugLog($"Generate selection from paint map. {ret.GetResultString()}");
                                if (ret.IsError())
                                {
                                    sharePreBuildData.buildResult.Merge(ret);
                                    throw new MagicaClothProcessingException();
                                }

                                selectionData.Merge(renderSelectionData);
                            }
                            isValidSelection = selectionData?.IsValid() ?? false;

                            if (renderSelectionData?.IsValid() ?? false)
                            {
                                float mergin = renderMesh.CalcSelectionMergin(sdata.reductionSetting);
                                mergin = math.max(mergin, Define.System.MinimumGridSize);

                                renderMesh.SelectionMesh(renderSelectionData, clothTransformRecord.localToWorldMatrix, mergin);
                                if (renderMesh.IsError)
                                {
                                    sharePreBuildData.buildResult.Merge(renderMesh.result);
                                    throw new MagicaClothProcessingException();
                                }
                                Develop.DebugLog($"(SELECTION) {renderMesh}");
                            }

                            renderMesh.result.SetSuccess();

                            proxyMesh.AddMesh(renderMesh);

                            renderMeshList.Add(renderMesh);
                            renderMesh = null;
                        }
                        catch (MagicaClothProcessingException)
                        {
                            throw;
                        }
                        catch (Exception exception)
                        {
                            Debug.LogException(exception);
                            sharePreBuildData.buildResult.SetError(Define.Result.ClothProcess_Exception);
                            throw;
                        }
                        finally
                        {
                            renderMesh?.Dispose();
                        }
                    }
                    Develop.DebugLog($"(MERGE) {proxyMesh}");

                    if (proxyMesh.VertexCount > 1)
                    {
                        if (sdata.reductionSetting.IsEnabled)
                        {
                            proxyMesh.Reduction(sdata.reductionSetting, System.Threading.CancellationToken.None);
                            if (proxyMesh.IsError)
                            {
                                sharePreBuildData.buildResult.Merge(proxyMesh.result);
                                throw new MagicaClothProcessingException();
                            }

                            Develop.DebugLog($"(REDUCTION) {proxyMesh}");
                        }
                    }
                }
                else if (clothType == ClothProcess.ClothType.BoneCloth || clothType == ClothProcess.ClothType.BoneSpring)
                {
                    var boneClothSetupData = setupDataList[0];
                    proxyMesh.ImportFrom(boneClothSetupData, 0);
                    if (proxyMesh.IsError)
                    {
                        sharePreBuildData.buildResult.Merge(proxyMesh.result);
                        throw new MagicaClothProcessingException();
                    }
                    Develop.DebugLog($"(IMPORT) {proxyMesh}");

                    if (isValidSelection == false)
                    {
                        selectionData = new SelectionData(proxyMesh, float4x4.identity);
                        if (selectionData.Count > 0)
                        {
                            selectionData.Fill(VertexAttribute.Move);

                            foreach (int id in boneClothSetupData.rootTransformIdList)
                            {
                                int rootIndex = boneClothSetupData.GetTransformIndexFromId(id);
                                selectionData.attributes[rootIndex] = VertexAttribute.Fixed;
                            }
                            isValidSelection = selectionData.IsValid();
                        }
                    }
                }

                if (proxyMesh.joinIndices.IsCreated == false)
                {
                    proxyMesh.joinIndices = new Unity.Collections.NativeArray<int>(proxyMesh.VertexCount, Unity.Collections.Allocator.Persistent);
                    JobUtility.SerialNumberRun(proxyMesh.joinIndices, proxyMesh.VertexCount);
                }

                proxyMesh.Optimization();
                if (proxyMesh.IsError)
                {
                    sharePreBuildData.buildResult.Merge(proxyMesh.result);
                    throw new MagicaClothProcessingException();
                }
                Develop.DebugLog($"(OPTIMIZE) {proxyMesh}");

                if (isValidSelection)
                {
                    proxyMesh.ApplySelectionAttribute(selectionData);
                    if (proxyMesh.IsError)
                    {
                        sharePreBuildData.buildResult.Merge(proxyMesh.result);
                        throw new MagicaClothProcessingException();
                    }
                }

                proxyMesh.ConvertProxyMesh(sdata, clothTransformRecord, customSkinningBoneRecords, normalAdjustmentTransformRecord);
                if (proxyMesh.IsError)
                {
                    sharePreBuildData.buildResult.Merge(proxyMesh.result);
                    throw new MagicaClothProcessingException();
                }
                Develop.DebugLog($"(PROXY) {proxyMesh}");

                if (proxyMesh.VertexCount > Define.System.MaxProxyMeshVertexCount)
                {
                    sharePreBuildData.buildResult.SetError(Define.Result.ProxyMesh_Over32767Vertices);
                    throw new MagicaClothProcessingException();
                }
                if (proxyMesh.EdgeCount > Define.System.MaxProxyMeshEdgeCount)
                {
                    sharePreBuildData.buildResult.SetError(Define.Result.ProxyMesh_Over32767Edges);
                    throw new MagicaClothProcessingException();
                }
                if (proxyMesh.TriangleCount > Define.System.MaxProxyMeshTriangleCount)
                {
                    sharePreBuildData.buildResult.SetError(Define.Result.ProxyMesh_Over32767Triangles);
                    throw new MagicaClothProcessingException();
                }

                if (proxyMesh.IsError)
                {
                    sharePreBuildData.buildResult.Merge(proxyMesh.result);
                    throw new MagicaClothProcessingException();
                }
                proxyMesh.result.SetSuccess();
                Develop.DebugLog("CreateProxyMesh finish!");

                if (clothType == ClothProcess.ClothType.MeshCloth)
                {
                    foreach (VirtualMesh renderMesh in renderMeshList)
                    {
                        renderMesh.Mapping(proxyMesh);
                        if (renderMesh.IsError)
                        {
                            sharePreBuildData.buildResult.Merge(renderMesh.result);
                            throw new MagicaClothProcessingException();
                        }
                        Develop.DebugLog($"(MAPPING) {renderMesh}");
                    }
                }

                var parameters = cloth.SerializeData.GetClothParameters();
                var distanceConstraintData = DistanceConstraint.CreateData(proxyMesh, parameters);
                if (distanceConstraintData != null)
                {
                    if (distanceConstraintData.result.IsSuccess())
                    {
                        sharePreBuildData.distanceConstraintData = distanceConstraintData;
                    }
                    else
                    {
                        sharePreBuildData.buildResult.Merge(distanceConstraintData.result);
                        throw new MagicaClothProcessingException();
                    }
                }
                var bendingConstraintData = TriangleBendingConstraint.CreateData(proxyMesh, parameters);
                if (bendingConstraintData != null)
                {
                    if (bendingConstraintData.result.IsSuccess())
                    {
                        sharePreBuildData.bendingConstraintData = bendingConstraintData;
                    }
                    else
                    {
                        sharePreBuildData.buildResult.Merge(bendingConstraintData.result);
                        throw new MagicaClothProcessingException();
                    }
                }
                var inertiaConstraintData = InertiaConstraint.CreateData(proxyMesh, parameters);
                if (inertiaConstraintData != null)
                {
                    if (inertiaConstraintData.result.IsSuccess())
                    {
                        sharePreBuildData.inertiaConstraintData = inertiaConstraintData;
                    }
                    else
                    {
                        sharePreBuildData.buildResult.Merge(inertiaConstraintData.result);
                        throw new MagicaClothProcessingException();
                    }
                }

                sharePreBuildData.buildScale = clothTransformRecord.scale;
                sharePreBuildData.proxyMesh = proxyMesh.ShareSerialize();
                uniquePreBuildData.proxyMesh = proxyMesh.UniqueSerialize();
                foreach (VirtualMesh renderMesh in renderMeshList)
                {
                    sharePreBuildData.renderMeshList.Add(renderMesh.ShareSerialize());
                    uniquePreBuildData.renderMeshList.Add(renderMesh.UniqueSerialize());
                }

                sharePreBuildData.buildResult.SetSuccess();

                Develop.DebugLog(sharePreBuildData);
            }
            catch (MagicaClothProcessingException)
            {
                if (sharePreBuildData.buildResult.IsError() == false)
                    sharePreBuildData.buildResult.SetError(Define.Result.PreBuildData_MagicaClothException);
                sharePreBuildData.buildResult.DebugLog();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                sharePreBuildData.buildResult.SetError(Define.Result.PreBuildData_UnknownError);
            }
            finally
            {
                setupDataList.ForEach(x => x.Dispose());
                setupDataList.Clear();

                renderMeshList.ForEach(x => x?.Dispose());
                renderMeshList.Clear();

                proxyMesh?.Dispose();
                proxyMesh = null;

                uniquePreBuildData.buildResult = sharePreBuildData.buildResult;
            }

        }
    }
}
