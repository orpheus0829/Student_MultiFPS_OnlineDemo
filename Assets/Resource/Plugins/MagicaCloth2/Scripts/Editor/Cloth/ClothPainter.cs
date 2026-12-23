// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;

namespace MagicaCloth2
{
    [InitializeOnLoad]
    public class ClothPainter
    {
        public enum PaintMode
        {
            None,

            Attribute,

            Motion,
        }

        static PaintMode paintMode = PaintMode.None;

        static MagicaCloth cloth = null;

        static MagicaClothEditor clothEditor = null;

        static VirtualMeshContainer editMeshContainer = null;

        static SelectionData selectionData = null;

        static SelectionData initSelectionData = null;

        internal const int WindowWidth = 200;
        internal const int WindowHeight = 200;

        const int PointFlag_Selecting = 1;

        internal struct Point : IComparable<Point>
        {
            public int vindex;
            public float distance;
            public BitField32 flag;

            public int CompareTo(Point other)
            {
                if (distance != other.distance)
                    return distance < other.distance ? 1 : -1;
                else if (vindex != other.vindex)
                    return vindex < other.vindex ? 1 : -1;
                else
                    return 0;
            }
        }
        static NativeList<Point> dispPointList;
        static NativeArray<float3> pointWorldPositions;
        static VirtualMeshRaycastHit rayhit = default;
        static bool oldShowAll = false;
        static bool forceUpdate = false;

        static ClothPainter()
        {
            SceneView.duringSceneGui += OnGUI;
        }

        public static void EnterPaint(PaintMode mode, MagicaClothEditor editor, MagicaCloth clothComponent, VirtualMeshContainer cmesh, SelectionData sdata)
        {
            Develop.DebugLog($"EnterPaint");

            paintMode = mode;
            cloth = clothComponent;
            clothEditor = editor;
            editMeshContainer = cmesh;
            selectionData = sdata;
            initSelectionData = sdata.Clone();
            rayhit = default;
            forceUpdate = true;

            dispPointList = new NativeList<Point>(cmesh.shareVirtualMesh.VertexCount, Allocator.Persistent);
            pointWorldPositions = new NativeArray<float3>(cmesh.shareVirtualMesh.VertexCount, Allocator.Persistent);

            Undo.undoRedoPerformed += UndoRedoCallback;
        }

        public static void ExitPaint()
        {
            Develop.DebugLog($"ExitPaint");

            cloth = null;
            clothEditor = null;
            editMeshContainer = null;
            selectionData = null;
            initSelectionData = null;
            rayhit = default;

            if (dispPointList.IsCreated)
                dispPointList.Dispose();
            if (pointWorldPositions.IsCreated)
                pointWorldPositions.Dispose();

            Undo.undoRedoPerformed -= UndoRedoCallback;
        }

        static void UndoRedoCallback()
        {

            if (EditorApplication.isPlaying)
                return;

            if (cloth == null || editMeshContainer == null || selectionData == null || editMeshContainer.shareVirtualMesh.IsSuccess == false)
                return;

            selectionData = clothEditor.GetSelectionData(cloth, editMeshContainer.shareVirtualMesh);

            forceUpdate = true;
        }

        public static bool HasEditCloth(MagicaCloth clothComponent)
        {
            return cloth == clothComponent;
        }

        public static bool IsPainting()
        {
            return cloth != null;
        }

        static void OnGUI(SceneView sceneView)
        {
            if (EditorApplication.isPlaying)
                return;

            if (SceneView.lastActiveSceneView != sceneView)
                return;

            if (cloth == null || editMeshContainer == null || editMeshContainer.shareVirtualMesh == null || selectionData == null)
                return;
            if (editMeshContainer.shareVirtualMesh.IsSuccess == false || selectionData.IsValid() == false)
                return;

            var windata = ScriptableSingleton<ClothPainterWindowData>.instance;

            Camera cam = SceneView.currentDrawingSceneView.camera;
            Ray ray = HandleUtility.GUIPointToWorldRay(Event.current.mousePosition);
            Vector3 spos = ray.origin;
            Vector3 epos = spos + ray.direction * 1000.0f;

            float rayAngle = Vector3.Angle(cam.transform.forward, ray.direction);
            float nearPlaneDistance = cam.orthographic ? cam.nearClipPlane : cam.nearClipPlane / math.cos(math.radians(rayAngle));
            float nearPlaneVSize = cam.orthographic ? cam.orthographicSize : math.tan(math.radians(cam.fieldOfView * 0.5f)) * cam.nearClipPlane * 2;
            float brushSizeThrough = nearPlaneVSize * windata.brushSizeThrough;

            var sp = HandleUtility.GUIPointToScreenPixelCoordinate(Event.current.mousePosition);
            var cursorViewpos = cam.ScreenToViewportPoint(sp);
            cursorViewpos = math.remap(new float3(0), new float3(1), new float3(-1), new float3(1), cursorViewpos);

            var t = cloth.ClothTransform;

            bool repaint = false;
            bool updatePoint = false;

            float pointSize = windata.drawPointSize;

            bool showAll = windata.backFaceCulling == false;

            if (Event.current.type == EventType.MouseMove || Event.current.type == EventType.MouseDrag || oldShowAll != showAll || forceUpdate)
            {
                oldShowAll = showAll;
                forceUpdate = false;
                updatePoint = true;
            }

            if (Event.current.type == EventType.MouseDown && Event.current.button == 0 && !Event.current.alt)
            {
                ApplyPaint(windata, dispPointList);

                int controlId = GUIUtility.GetControlID(FocusType.Passive);
                GUIUtility.hotControl = controlId;
                Event.current.Use();
            }
            if (Event.current.type == EventType.MouseDrag && Event.current.button == 0 && !Event.current.alt)
            {
                ApplyPaint(windata, dispPointList);

                Event.current.Use();
            }
            if (Event.current.type == EventType.MouseUp && Event.current.button == 0 && !Event.current.alt)
            {
                ApplySelectionData();

                GUIUtility.hotControl = 0;
                Event.current.Use();
            }

            if (Event.current.type == EventType.Repaint)
            {
                if (windata.through)
                {
                    Handles.matrix = Matrix4x4.identity;
                    Handles.zTest = UnityEngine.Rendering.CompareFunction.Always;
                    var dpos = spos + ray.direction * nearPlaneDistance;
                    var dnor = cam.transform.forward;
                    Handles.color = new Color(0.6f, 0.2f, 1.0f, 0.3f);
                    Handles.DrawSolidDisc(dpos, dnor, brushSizeThrough);
                }
                else if (rayhit.IsValid())
                {
                    Handles.matrix = Matrix4x4.identity;
                    Handles.zTest = UnityEngine.Rendering.CompareFunction.Always;
                    var dpos = t.TransformPoint(rayhit.position);
                    var dnor = t.TransformDirection(rayhit.normal);
                    Handles.color = new Color(0.3f, 0.5f, 1.0f, 0.4f);
                    Handles.DrawSolidDisc(dpos, dnor, windata.brushSize);
                }

                Handles.lighting = true;
                Handles.zTest = windata.zTest ? UnityEngine.Rendering.CompareFunction.LessEqual : UnityEngine.Rendering.CompareFunction.Always;
                Handles.matrix = Matrix4x4.identity;
                int cnt = dispPointList.Length;
                for (int i = 0; i < cnt; i++)
                {
                    var point = dispPointList[i];

                    Color col = Color.black;
                    var attr = selectionData.attributes[point.vindex];
                    switch (paintMode)
                    {
                        case PaintMode.Attribute:
                            if (attr.IsMove()) col = Color.green;
                            else if (attr.IsFixed()) col = Color.red;
                            else col = Color.gray;
                            break;
                        case PaintMode.Motion:
                            if (attr.IsMotion()) col = Color.cyan;
                            else col = Color.gray;
                            break;
                    }

                    if (point.flag.IsSet(PointFlag_Selecting))
                    {
                        col = Color.yellow;
                    }

                    var pos = pointWorldPositions[point.vindex];
                    Handles.color = col;
                    Handles.SphereHandleCap(0, pos, Quaternion.identity, windata.drawPointSize, EventType.Repaint);
                }

                if (windata.showShape)
                    ClothEditorUtility.DrawClothEditor(editMeshContainer, ClothEditorUtility.PaintSettings, cloth.SerializeData, true, windata.backFaceCulling, true);
            }

            string title = string.Empty;
            switch (paintMode)
            {
                case PaintMode.Attribute:
                    title = "Movement attribute paint";
                    break;
                case PaintMode.Motion:
                    title = "Max Distance/Backstop paint";
                    break;
            }
            var rect = GUILayout.Window(71903439, windata.windowRect, DoWindow, title);
            rect.x = Mathf.Clamp(rect.x, 0, Mathf.Max(sceneView.position.width - rect.width, 0));
            rect.y = Mathf.Clamp(rect.y, 0, Mathf.Max(sceneView.position.height - rect.height - 25, 0));
            rect.width = WindowWidth;
            rect.height = WindowHeight;
            windata.windowRect = rect;

            if (updatePoint)
            {
                UpdatePoint(
                    windata.through,
                    t, cam, ray, showAll,
                    windata.through ? windata.brushSizeThrough : windata.brushSize,
                    windata.through ? cursorViewpos : t.TransformPoint(rayhit.position),
                    windata.drawPointSize
                    );
                repaint = true;
            }

            if (repaint)
                sceneView.Repaint();
        }

        static void UpdatePoint(bool through, Transform ct, Camera cam, Ray ray, bool showAll, float brushSize, float3 brushPos, float pointSize)
        {
            CreateDispPointList(through, ct, cam, showAll, brushSize, brushPos).Complete();

            rayhit = editMeshContainer.shareVirtualMesh.IntersectRayMesh(ray.origin, ray.direction, showAll, pointSize);
        }

        static JobHandle CreateDispPointList(
            bool through, Transform ct, Camera cam,
            bool showAll, float brushSize, float3 brushPosition, JobHandle jobHandle = default
            )
        {
            dispPointList.Clear();

            var editMesh = editMeshContainer.shareVirtualMesh;
            int vcnt = editMesh.VertexCount;
            if (vcnt == 0)
                return jobHandle;

            var localCameraDirection = ct.InverseTransformDirection(cam.transform.forward);

            var job = new CreateDispPointListJob()
            {
                through = through,
                LtoW = ct.localToWorldMatrix,
                showAll = showAll,

                cameraPosition = cam.transform.position,
                cameraDirection = localCameraDirection,

                cameraProjectionMatrix = cam.projectionMatrix,
                worldToCameraMatrix = cam.worldToCameraMatrix,
                cameraAspectRatio = cam.aspect,

                useBrush = through || rayhit.IsValid(),
                brushPosition = brushPosition,
                brushSize = brushSize,

                localPositions = editMesh.localPositions.GetNativeArray(),
                localNormals = editMesh.localNormals.GetNativeArray(),
                vertexToTriangles = editMesh.vertexToTriangles,

                pointWorldPositions = pointWorldPositions,
                dispPointList = dispPointList.AsParallelWriter(),
            };
            jobHandle = job.Schedule(vcnt, 16, jobHandle);

            var job2 = new SortDispPointJob()
            {
                dispPointList = dispPointList,
            };
            jobHandle = job2.Schedule(jobHandle);

            return jobHandle;
        }

        [BurstCompile]
        struct CreateDispPointListJob : IJobParallelFor
        {
            public bool through;
            public float4x4 LtoW;
            public bool showAll;

            public float3 cameraPosition;
            public float3 cameraDirection;
            public float4x4 cameraProjectionMatrix;
            public float4x4 worldToCameraMatrix;
            public float cameraAspectRatio;

            public bool useBrush;
            public float3 brushPosition;
            public float brushSize;

            [Unity.Collections.ReadOnly]
            public NativeArray<float3> localPositions;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> localNormals;
            [Unity.Collections.ReadOnly]
            public NativeArray<FixedList32Bytes<uint>> vertexToTriangles;

            [Unity.Collections.WriteOnly]
            public NativeArray<float3> pointWorldPositions;
            [Unity.Collections.WriteOnly]
            public NativeList<Point>.ParallelWriter dispPointList;

            public void Execute(int vindex)
            {
                var lpos = localPositions[vindex];
                var wpos = math.transform(LtoW, lpos);
                pointWorldPositions[vindex] = wpos;

                float dist = math.distance(cameraPosition, wpos);

                bool show;
                if (showAll)
                {
                    show = true;
                }
                else
                {
                    if (vertexToTriangles[vindex].Length == 0)
                        show = true;
                    else
                    {
                        show = math.dot(cameraDirection, localNormals[vindex]) < 0.0f;
                    }
                }

                if (show)
                {
                    var flag = new BitField32();

                    if (useBrush)
                    {
                        if (through)
                        {
                            var cpos = math.mul(worldToCameraMatrix, new float4(wpos, 1));
                            var vpos = math.mul(cameraProjectionMatrix, new float4(cpos.xyz, 1));
                            vpos /= vpos.w;

                            float2 v = vpos.xy - brushPosition.xy;
                            v.x *= cameraAspectRatio;
                            var bdist = math.length(v);
                            if (bdist <= brushSize)
                                flag.SetBits(PointFlag_Selecting, true);
                        }
                        else
                        {
                            var bdist = math.distance(brushPosition, wpos);
                            if (bdist <= brushSize)
                                flag.SetBits(PointFlag_Selecting, true);
                        }
                    }

                    dispPointList.AddNoResize(new Point() { vindex = vindex, distance = dist, flag = flag });
                }
            }
        }

        [BurstCompile]
        struct SortDispPointJob : IJob
        {
            public NativeList<Point> dispPointList;

            public void Execute()
            {
                if (dispPointList.Length > 1)
                    dispPointList.Sort();
            }
        }

        internal static void CalcPointCameraDistance(NativeArray<float3> positions, int positonOffset, float4x4 LtoW, float3 camPos, NativeList<Point> pointList)
        {
            int cnt = pointList.Length;
            if (cnt <= 1)
                return;

            var job = new CalcCameraDistanceJob()
            {
                LtoW = LtoW,
                cameraPosition = camPos,
                positions = positions,
                pointList = pointList,
                positionOffset = positonOffset,
            };
            job.Run(cnt);

            var job2 = new SortDispPointJob()
            {
                dispPointList = pointList,
            };
            job2.Run();
        }


        [BurstCompile]
        struct CalcCameraDistanceJob : IJobParallelFor
        {
            public float4x4 LtoW;

            public float3 cameraPosition;

            [Unity.Collections.ReadOnly]
            public NativeArray<float3> positions;

            [NativeDisableParallelForRestriction]
            public NativeList<Point> pointList;
            public int positionOffset;

            public void Execute(int index)
            {
                var point = pointList[index];

                var lpos = positions[positionOffset + point.vindex];
                var wpos = math.transform(LtoW, lpos);

                float dist = math.distance(cameraPosition, wpos);
                point.distance = dist;

                pointList[index] = point;
            }
        }

        static void ApplyPaint(ClothPainterWindowData windata, NativeList<Point> applyPointList)
        {
            int cnt = applyPointList.Length;
            for (int i = 0; i < cnt; i++)
            {
                var point = applyPointList[i];
                if (point.flag.IsSet(PointFlag_Selecting) == false)
                    continue;

                var attr = selectionData.attributes[point.vindex];
                bool change = false;

                switch (paintMode)
                {
                    case PaintMode.Attribute:
                        if (windata.editAttribute == 0 && attr.IsMove() == false)
                        {
                            attr.SetFlag(VertexAttribute.Flag_Move, true);
                            attr.SetFlag(VertexAttribute.Flag_Fixed, false);
                            change = true;
                        }
                        else if (windata.editAttribute == 1 && attr.IsFixed() == false)
                        {
                            attr.SetFlag(VertexAttribute.Flag_Move, false);
                            attr.SetFlag(VertexAttribute.Flag_Fixed, true);
                            change = true;
                        }
                        else if (windata.editAttribute == 3 && attr.IsInvalid() == false)
                        {
                            attr.SetFlag(VertexAttribute.Flag_Move, false);
                            attr.SetFlag(VertexAttribute.Flag_Fixed, false);
                            change = true;
                        }

                        break;
                    case PaintMode.Motion:
                        if (windata.editMotion == 0 && attr.IsMotion() == false)
                        {
                            attr.SetFlag(VertexAttribute.Flag_InvalidMotion, false);
                            change = true;
                        }
                        else if (windata.editMotion == 1 && attr.IsMotion())
                        {
                            attr.SetFlag(VertexAttribute.Flag_InvalidMotion, true);
                            change = true;
                        }
                        break;
                }

                if (change)
                    selectionData.attributes[point.vindex] = attr;
            }
        }

        static void ApplySelectionData()
        {
            selectionData.userEdit = true;
            if (clothEditor != null)
                clothEditor.ApplyClothPainter(selectionData);

            selectionData = selectionData.Clone();
        }

        static void Fill(ClothPainterWindowData windata)
        {
            int vcnt = editMeshContainer.shareVirtualMesh.VertexCount;
            using var fillDispPointList = new NativeList<Point>(vcnt, Allocator.TempJob);
            BitField32 flag = new();
            flag.SetBits(PointFlag_Selecting, true);
            for (int i = 0; i < vcnt; i++)
            {
                var p = new Point()
                {
                    vindex = i,
                    distance = 0,
                    flag = flag,
                };
                fillDispPointList.Add(p);
            }

            ApplyPaint(windata, fillDispPointList);

            ApplySelectionData();
        }


        static void DoWindow(int unusedWindowID)
        {
            var windata = ScriptableSingleton<ClothPainterWindowData>.instance;



            const float sliderLableWidth = 80;
            const float sliderWidth = 180;
            using (var h = new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("Point Size", GUILayout.Width(sliderLableWidth));
                windata.drawPointSize = EditorGUILayout.Slider(GUIContent.none, windata.drawPointSize, 0.001f, 0.1f, GUILayout.Width(sliderWidth));
            }

            using (var h = new EditorGUILayout.HorizontalScope())
            {
                if (windata.through)
                {
                    EditorGUILayout.LabelField("Brush Size T", GUILayout.Width(sliderLableWidth));
                    windata.brushSizeThrough = EditorGUILayout.Slider(GUIContent.none, windata.brushSizeThrough, 0.01f, 0.3f, GUILayout.Width(sliderWidth));
                }
                else
                {
                    EditorGUILayout.LabelField("Brush Size", GUILayout.Width(sliderLableWidth));
                    windata.brushSize = EditorGUILayout.Slider(GUIContent.none, windata.brushSize, 0.001f, 0.2f, GUILayout.Width(sliderWidth));
                }
            }

            EditorGUILayout.Space();

            const float toggleLableWidth = 80;
            const float toggleButtonWidth = 30;
            using (var h = new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("Shape", GUILayout.Width(toggleLableWidth));
                windata.showShape = EditorGUILayout.Toggle(GUIContent.none, windata.showShape, GUILayout.Width(toggleButtonWidth));

                EditorGUILayout.LabelField("Culling", GUILayout.Width(toggleLableWidth));
                windata.backFaceCulling = EditorGUILayout.Toggle(GUIContent.none, windata.backFaceCulling, GUILayout.Width(toggleButtonWidth));
            }

            using (var h = new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("Z-Test", GUILayout.Width(toggleLableWidth));
                windata.zTest = EditorGUILayout.Toggle(GUIContent.none, windata.zTest, GUILayout.Width(toggleButtonWidth));

                EditorGUILayout.LabelField("Through", GUILayout.Width(toggleLableWidth));
                windata.through = EditorGUILayout.Toggle(GUIContent.none, windata.through, GUILayout.Width(toggleButtonWidth));
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Paint Attribute");
            Color bcol = GUI.backgroundColor;
            using (new EditorGUILayout.HorizontalScope())
            {
                if (paintMode == PaintMode.Attribute)
                {
                    int nowAttr = windata.editAttribute;
                    for (int i = 0; i < 4; i++)
                    {
                        if (i == 2)
                            continue;

                        Color col = Color.black;
                        string title = string.Empty;
                        switch (i)
                        {
                            case 0:
                                col = Color.green;
                                title = "Move";
                                break;
                            case 1:
                                col = Color.red;
                                title = "Fixed";
                                break;
                            case 2:
                                col = Color.blue;
                                title = "Ignore";
                                break;
                            case 3:
                                col = Color.gray;
                                title = "Invalid";
                                break;
                        }
                        GUI.backgroundColor = i == nowAttr ? col : Color.gray;
                        bool ret = GUILayout.Toggle(i == nowAttr, title, EditorStyles.miniButton);
                        if (ret)
                        {
                            nowAttr = i;
                        }
                    }
                    windata.editAttribute = nowAttr;
                }
                else if (paintMode == PaintMode.Motion)
                {
                    int nowAttr = windata.editMotion;
                    for (int i = 0; i < 2; i++)
                    {
                        var col = i == 0 ? Color.cyan : Color.red;
                        GUI.backgroundColor = i == nowAttr ? col : Color.gray;
                        bool ret = GUILayout.Toggle(i == nowAttr, i == 0 ? "Valid" : "Invalid", EditorStyles.miniButton);
                        if (ret)
                        {
                            nowAttr = i;
                        }
                    }
                    windata.editMotion = nowAttr;
                }
            }
            GUI.backgroundColor = bcol;

            EditorGUILayout.Space();
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Fill", GUILayout.Width(70)))
                {
                    Fill(windata);
                }

                GUILayout.FlexibleSpace();

                if (GUILayout.Button("Exit"))
                {
                    ClothEditorManager.ApplyInitData(cloth, global: true);

                    cloth = null;

                    if (initSelectionData.Compare(selectionData) == false)
                    {
                        Develop.DebugLog($"Change selection data!");
                        if (clothEditor != null)
                            clothEditor.UpdateEditMesh();
                    }

                    ExitPaint();
                }
                EditorGUILayout.Space();
            }

            GUI.DragWindow();
        }
    }

    public class ClothPainterWindowData : ScriptableSingleton<ClothPainterWindowData>
    {
        public Rect windowRect = new Rect(100, 100, ClothPainter.WindowWidth, ClothPainter.WindowHeight);

        public float drawPointSize = 0.02f;

        public float brushSize = 0.05f;

        public float brushSizeThrough = 0.1f;

        public bool backFaceCulling = true;

        public bool showShape = true;

        public bool zTest = false;

        public bool through = false;

        public int editAttribute = 0;

        public int editMotion = 0;
    }
}
