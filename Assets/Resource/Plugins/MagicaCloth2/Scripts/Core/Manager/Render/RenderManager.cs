// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using System.Collections.Generic;
using System.Text;
using Unity.Collections;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;

namespace MagicaCloth2
{
    public class RenderManager : IManager, IValid
    {
        Dictionary<int, RenderData> renderDataDict = new Dictionary<int, RenderData>();

        public const int RenderDataFlag_UseCustomMesh = 0;
        public const int RenderDataFlag_WritePositionNormal = 1;
        public const int RenderDataFlag_WriteBoneWeight = 2;
        public const int RenderDataFlag_HasMeshTangent = 4;
        public const int RenderDataFlag_HasTangent = 5;
        public const int RenderDataFlag_WriteTangent = 6;
        public const int RenderDataFlag_HasSkinnedMesh = 7;
        public const int RenderDataFlag_HasBoneWeight = 8;

        public struct RenderDataWork : IValid
        {
            public BitField32 flag;

            public DataChunk renderMeshPositionAndNormalChunk;
            public DataChunk renderMeshTangentChunk;
            public DataChunk renderMeshBoneWeightChunk;

            public BoneWeight centerBoneWeight;

            public FixedList32Bytes<short> mappingDataIndexList;

            public bool IsValid()
            {
                return renderMeshPositionAndNormalChunk.IsValid;
            }

            public bool UseCustomMesh => flag.IsSet(RenderDataFlag_UseCustomMesh);
            public bool HasMeshTangent => flag.IsSet(RenderDataFlag_HasMeshTangent);
            public bool HasTangent => flag.IsSet(RenderDataFlag_HasTangent);
            public bool HasBoneWeight => flag.IsSet(RenderDataFlag_HasBoneWeight);

            public void AddMappingIndex(int mindex)
            {
                mappingDataIndexList.Add((short)mindex);
            }

            public void RemoveMappingIndex(int mindex)
            {
                mappingDataIndexList.MC2RemoveItemAtSwapBack((short)mindex);
            }
        }
        public ExNativeArray<RenderDataWork> renderDataWorkArray;

        public int RenderDataWorkCount => renderDataWorkArray?.Count ?? 0;

        public ExNativeArray<float3> renderMeshPositions;
        public ExNativeArray<float3> renderMeshNormals;
        public ExNativeArray<float4> renderMeshTangents;
        public ExNativeArray<BoneWeight> renderMeshBoneWeights;

        bool isValid = false;

        public void Initialize()
        {
            Dispose();

            const int capacity = 0;
            const bool create = true;
            renderDataWorkArray = new ExNativeArray<RenderDataWork>(capacity, create);
            renderMeshPositions = new ExNativeArray<float3>(capacity, create);
            renderMeshNormals = new ExNativeArray<float3>(capacity, create);
            renderMeshTangents = new ExNativeArray<float4>(capacity, create);
            renderMeshBoneWeights = new ExNativeArray<BoneWeight>(capacity, create);

            MagicaManager.afterDelayedDelegate += PreRenderingUpdate;

            isValid = true;
        }

        public void EnterdEditMode()
        {
            Dispose();
        }

        public void Dispose()
        {
            isValid = false;

            lock (renderDataDict)
            {
                foreach (var rinfo in renderDataDict.Values)
                {
                    rinfo?.Dispose();
                }
            }
            renderDataDict.Clear();

            renderDataWorkArray?.Dispose();
            renderMeshPositions?.Dispose();
            renderMeshNormals?.Dispose();
            renderMeshTangents?.Dispose();
            renderMeshBoneWeights?.Dispose();
            renderDataWorkArray = null;
            renderMeshPositions = null;
            renderMeshNormals = null;
            renderMeshBoneWeights = null;
            renderMeshTangents = null;

            MagicaManager.afterDelayedDelegate -= PreRenderingUpdate;
        }

        public bool IsValid()
        {
            return isValid;
        }

        public int AddRenderer(
            Renderer ren,
            RenderSetupData referenceSetupData,
            RenderSetupData.UniqueSerializationData referenceUniqueSetupData,
            RenderSetupSerializeData referenceInitSetupData
            )
        {
            if (isValid == false)
                return 0;
            Debug.Assert(ren);

            int handle = ren.GetInstanceID();

            lock (renderDataDict)
            {
                if (renderDataDict.ContainsKey(handle) == false)
                {
                    var rdata = new RenderData();
                    rdata.Initialize(ren, referenceSetupData, referenceUniqueSetupData, referenceInitSetupData);
                    renderDataDict.Add(handle, rdata);
                }

                renderDataDict[handle].AddReferenceCount();
            }

            return handle;
        }

        public bool RemoveRenderer(int handle)
        {
            if (isValid == false)
                return false;

            bool delete = false;

            Debug.Assert(renderDataDict.ContainsKey(handle));

            lock (renderDataDict)
            {
                if (renderDataDict.ContainsKey(handle))
                {
                    var rdata = renderDataDict[handle];
                    if (rdata.RemoveReferenceCount() == 0)
                    {
                        rdata.Dispose();

                        renderDataDict.Remove(handle);

                        delete = true;
                    }
                }
            }

            return delete;
        }

        public RenderData GetRendererData(int handle)
        {
            if (isValid == false)
                return null;

            lock (renderDataDict)
            {
                if (renderDataDict.ContainsKey(handle))
                    return renderDataDict[handle];
                else
                    return null;

            }
        }

        public int AddRenderDataWork(RenderData rdata)
        {
            if (isValid == false)
                return -1;

            var wdata = new RenderDataWork();

            wdata.flag.SetBits(RenderDataFlag_HasMeshTangent, rdata.originalMesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Tangent));

            wdata.flag.SetBits(RenderDataFlag_HasSkinnedMesh, rdata.HasSkinnedMesh);
            wdata.flag.SetBits(RenderDataFlag_HasBoneWeight, rdata.HasBoneWeight);

            var centerBoneWeight = new BoneWeight();
            centerBoneWeight.boneIndex0 = rdata.setupData.renderTransformIndex;
            centerBoneWeight.weight0 = 1.0f;
            wdata.centerBoneWeight = centerBoneWeight;

            int vcnt = rdata.originalMesh.vertexCount;
            wdata.renderMeshPositionAndNormalChunk = renderMeshPositions.AddRange(vcnt);
            renderMeshNormals.AddRange(vcnt);
            if (wdata.HasMeshTangent)
                wdata.renderMeshTangentChunk = renderMeshTangents.AddRange(vcnt);
            if (wdata.HasBoneWeight)
            {
                wdata.renderMeshBoneWeightChunk = renderMeshBoneWeights.AddRange(vcnt);
            }

            var c = renderDataWorkArray.Add(wdata);
            return c.startIndex;
        }

        public void RemoveRenderDataWork(int index)
        {
            if (isValid == false)
                return;
            if (index < 0)
                return;

            ref var wdata = ref GetRenderDataWorkRef(index);
            if (wdata.renderMeshPositionAndNormalChunk.IsValid)
            {
                renderMeshPositions.Remove(wdata.renderMeshPositionAndNormalChunk);
                renderMeshNormals.Remove(wdata.renderMeshPositionAndNormalChunk);
            }
            if (wdata.renderMeshTangentChunk.IsValid)
            {
                renderMeshTangents.Remove(wdata.renderMeshTangentChunk);
            }
            if (wdata.renderMeshBoneWeightChunk.IsValid)
            {
                renderMeshBoneWeights.Remove(wdata.renderMeshBoneWeightChunk);
            }
            wdata.renderMeshPositionAndNormalChunk.Clear();
            wdata.renderMeshTangentChunk.Clear();
            wdata.renderMeshBoneWeightChunk.Clear();
            wdata.flag.Clear();

            renderDataWorkArray.RemoveAndFill(new DataChunk(index));
        }

        public ref RenderDataWork GetRenderDataWorkRef(int index)
        {
            return ref renderDataWorkArray.GetRef(index);
        }

        public bool IsSetRenderDataWorkFlag(int index, int flag)
        {
            ref var wdata = ref GetRenderDataWorkRef(index);
            return wdata.flag.IsSet(flag);
        }

        public void SetBitsRenderDataWorkFlag(int index, int flag, bool sw)
        {
            ref var wdata = ref GetRenderDataWorkRef(index);
            wdata.flag.SetBits(flag, sw);
        }

        public void StartUse(ClothProcess cprocess, int handle)
        {
            GetRendererData(handle)?.StartUse(cprocess);
        }

        public void EndUse(ClothProcess cprocess, int handle)
        {
            GetRendererData(handle)?.EndUse(cprocess);
        }

        static readonly ProfilerMarker writeMeshTimeProfiler = new ProfilerMarker("WriteMesh");

        void PreRenderingUpdate()
        {
            if (renderDataDict.Count == 0)
                return;

            writeMeshTimeProfiler.Begin();
            foreach (var rdata in renderDataDict.Values)
                rdata?.WriteMesh();
            writeMeshTimeProfiler.End();
        }

        public void InformationLog(StringBuilder allsb)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine($"========== Render Manager ==========");
            if (IsValid() == false)
            {
                sb.AppendLine($"Render Manager. Invalid.");
            }
            else
            {
                sb.AppendLine($"Render Manager. Count({renderDataDict.Count})");
                sb.AppendLine($"  [RenderMeshBuffer]");
                sb.AppendLine($"    -renderMeshPositions:{renderMeshPositions.ToSummary()}");
                sb.AppendLine($"    -renderMeshNormals:{renderMeshNormals.ToSummary()}");
                sb.AppendLine($"    -renderMeshTangents:{renderMeshTangents.ToSummary()}");

                sb.AppendLine($"  [RenderDataWork]");
                sb.AppendLine($"    -Count:{renderDataWorkArray.Count}");
                if (renderDataWorkArray.Count > 0)
                {
                    for (int j = 0; j < renderDataWorkArray.Count; j++)
                    {
                        var wdata = renderDataWorkArray[j];
                        if (wdata.IsValid() == false)
                            continue;
                        sb.AppendLine($"    [{j}] MappingListCount:{wdata.mappingDataIndexList.Length}");
                    }
                }

                sb.AppendLine($"  [RenderData]");
                foreach (var kv in renderDataDict)
                {
                    sb.Append(kv.Value.ToString());
                }
            }
            sb.AppendLine();
            Debug.Log(sb.ToString());
            allsb.Append(sb);
        }
    }
}
