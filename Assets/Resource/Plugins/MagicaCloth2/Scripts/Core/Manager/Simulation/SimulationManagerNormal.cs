// Magica Cloth 2.
// Copyright (c) 2025 MagicaSoft.
// https://magicasoft.jp
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;

namespace MagicaCloth2
{
    public partial class SimulationManager
    {
        [BurstCompile]
        unsafe struct SimulationNormalJob : IJobParallelFor
        {
            [Unity.Collections.ReadOnly]
            public NativeList<int> batchNormalTeamList;
            public float4 simulationPower;
            public float simulationDeltaTime;
            public int mappingCount;

            [NativeDisableParallelForRestriction]
            [NativeDisableContainerSafetyRestriction]
            public NativeArray<TeamManager.TeamData> teamDataArray;
            [NativeDisableParallelForRestriction]
            [NativeDisableContainerSafetyRestriction]
            public NativeArray<InertiaConstraint.CenterData> centerDataArray;
            [NativeDisableParallelForRestriction]
            [NativeDisableContainerSafetyRestriction]
            public NativeArray<TeamWindData> teamWindArray;
            [Unity.Collections.ReadOnly]
            public NativeArray<ClothParameters> parameterArray;

            public int windZoneCount;
            [Unity.Collections.ReadOnly]
            public NativeArray<WindManager.WindData> windDataArray;

            [NativeDisableParallelForRestriction]
            [NativeDisableContainerSafetyRestriction]
            public NativeArray<float3> transformPositionArray;
            [NativeDisableParallelForRestriction]
            [NativeDisableContainerSafetyRestriction]
            public NativeArray<quaternion> transformRotationArray;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> transformScaleArray;
            [Unity.Collections.ReadOnly]
            public NativeArray<float4x4> transformLocalToWorldMatrixArray;
            [NativeDisableParallelForRestriction]
            [NativeDisableContainerSafetyRestriction]
            public NativeArray<float3> transformLocalPositionArray;
            [NativeDisableParallelForRestriction]
            [NativeDisableContainerSafetyRestriction]
            public NativeArray<quaternion> transformLocalRotationArray;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> transformLocalScaleArray;

            [Unity.Collections.ReadOnly]
            public NativeArray<VertexAttribute> attributes;
            [Unity.Collections.ReadOnly]
            public NativeArray<float> depthArray;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> localPositions;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> localNormals;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> localTangents;
            [Unity.Collections.ReadOnly]
            public NativeArray<VirtualMeshBoneWeight> boneWeights;
            [Unity.Collections.ReadOnly]
            public NativeArray<int> skinBoneTransformIndices;
            [Unity.Collections.ReadOnly]
            public NativeArray<float4x4> skinBoneBindPoses;
            [NativeDisableParallelForRestriction]
            [NativeDisableContainerSafetyRestriction]
            public NativeArray<float3> positions;
            [NativeDisableParallelForRestriction]
            [NativeDisableContainerSafetyRestriction]
            public NativeArray<quaternion> rotations;
            [Unity.Collections.ReadOnly]
            public NativeArray<quaternion> vertexBindPoseRotations;
            [Unity.Collections.ReadOnly]
            public NativeArray<float> vertexDepths;
            [Unity.Collections.ReadOnly]
            public NativeArray<int> vertexRootIndices;
            [Unity.Collections.ReadOnly]
            public NativeArray<int> vertexParentIndices;
            [Unity.Collections.ReadOnly]
            public NativeArray<ushort> baseLineStartDataIndices;
            [Unity.Collections.ReadOnly]
            public NativeArray<ushort> baseLineDataCounts;
            [Unity.Collections.ReadOnly]
            public NativeArray<ushort> baseLineData;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> vertexLocalPositions;
            [Unity.Collections.ReadOnly]
            public NativeArray<quaternion> vertexLocalRotations;
            [Unity.Collections.ReadOnly]
            public NativeArray<uint> vertexChildIndexArray;
            [Unity.Collections.ReadOnly]
            public NativeArray<ushort> vertexChildDataArray;
            [Unity.Collections.ReadOnly]
            public NativeArray<ExBitFlag8> baseLineFlags;
            [Unity.Collections.ReadOnly]
            public NativeArray<int3> triangles;
            [NativeDisableParallelForRestriction]
            [NativeDisableContainerSafetyRestriction]
            public NativeArray<float3> triangleNormals;
            [NativeDisableParallelForRestriction]
            [NativeDisableContainerSafetyRestriction]
            public NativeArray<float3> triangleTangents;
            [Unity.Collections.ReadOnly]
            public NativeArray<float2> uvs;
            [Unity.Collections.ReadOnly]
            public NativeArray<FixedList32Bytes<uint>> vertexToTriangles;
            [Unity.Collections.ReadOnly]
            public NativeArray<quaternion> normalAdjustmentRotations;
            [Unity.Collections.ReadOnly]
            public NativeArray<quaternion> vertexToTransformRotations;
            [Unity.Collections.ReadOnly]
            public NativeArray<int2> edges;

            [NativeDisableParallelForRestriction]
            [NativeDisableContainerSafetyRestriction]
            public NativeArray<float3> nextPosArray;
            [NativeDisableParallelForRestriction]
            [NativeDisableContainerSafetyRestriction]
            public NativeArray<float3> oldPosArray;
            [NativeDisableParallelForRestriction]
            [NativeDisableContainerSafetyRestriction]
            public NativeArray<quaternion> oldRotArray;
            [NativeDisableParallelForRestriction]
            [NativeDisableContainerSafetyRestriction]
            public NativeArray<float3> basePosArray;
            [NativeDisableParallelForRestriction]
            [NativeDisableContainerSafetyRestriction]
            public NativeArray<quaternion> baseRotArray;
            [NativeDisableParallelForRestriction]
            [NativeDisableContainerSafetyRestriction]
            public NativeArray<float3> oldPositionArray;
            [NativeDisableParallelForRestriction]
            [NativeDisableContainerSafetyRestriction]
            public NativeArray<quaternion> oldRotationArray;
            [NativeDisableParallelForRestriction]
            [NativeDisableContainerSafetyRestriction]
            public NativeArray<float3> velocityPosArray;
            [NativeDisableParallelForRestriction]
            [NativeDisableContainerSafetyRestriction]
            public NativeArray<float3> dispPosArray;
            [NativeDisableParallelForRestriction]
            [NativeDisableContainerSafetyRestriction]
            public NativeArray<float3> velocityArray;
            [NativeDisableParallelForRestriction]
            [NativeDisableContainerSafetyRestriction]
            public NativeArray<float3> realVelocityArray;
            [NativeDisableParallelForRestriction]
            [NativeDisableContainerSafetyRestriction]
            public NativeArray<float> frictionArray;
            [NativeDisableParallelForRestriction]
            [NativeDisableContainerSafetyRestriction]
            public NativeArray<float> staticFrictionArray;
            [NativeDisableParallelForRestriction]
            [NativeDisableContainerSafetyRestriction]
            public NativeArray<float3> collisionNormalArray;

            [NativeDisableParallelForRestriction]
            [NativeDisableContainerSafetyRestriction]
            public NativeArray<ExBitFlag16> colliderFlagArray;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> colliderCenterArray;
            [Unity.Collections.ReadOnly]
            public NativeArray<float3> colliderSizeArray;
            [NativeDisableParallelForRestriction]
            [NativeDisableContainerSafetyRestriction]
            public NativeArray<float3> colliderFramePositions;
            [NativeDisableParallelForRestriction]
            [NativeDisableContainerSafetyRestriction]
            public NativeArray<quaternion> colliderFrameRotations;
            [NativeDisableParallelForRestriction]
            [NativeDisableContainerSafetyRestriction]
            public NativeArray<float3> colliderFrameScales;
            [NativeDisableParallelForRestriction]
            [NativeDisableContainerSafetyRestriction]
            public NativeArray<float3> colliderOldFramePositions;
            [NativeDisableParallelForRestriction]
            [NativeDisableContainerSafetyRestriction]
            public NativeArray<quaternion> colliderOldFrameRotations;
            [NativeDisableParallelForRestriction]
            [NativeDisableContainerSafetyRestriction]
            public NativeArray<float3> colliderNowPositions;
            [NativeDisableParallelForRestriction]
            [NativeDisableContainerSafetyRestriction]
            public NativeArray<quaternion> colliderNowRotations;
            [NativeDisableParallelForRestriction]
            [NativeDisableContainerSafetyRestriction]
            public NativeArray<float3> colliderOldPositions;
            [NativeDisableParallelForRestriction]
            [NativeDisableContainerSafetyRestriction]
            public NativeArray<quaternion> colliderOldRotations;
            [NativeDisableParallelForRestriction]
            [NativeDisableContainerSafetyRestriction]
            public NativeArray<ColliderManager.WorkData> colliderWorkDataArray;
            [Unity.Collections.ReadOnly]
            public NativeArray<int> colliderMainColliderIndices;

            [Unity.Collections.ReadOnly]
            public NativeArray<ushort> fixedArray;

            [Unity.Collections.ReadOnly]
            public NativeArray<uint> distanceIndexArray;
            [Unity.Collections.ReadOnly]
            public NativeArray<ushort> distanceDataArray;
            [Unity.Collections.ReadOnly]
            public NativeArray<float> distanceDistanceArray;

            [Unity.Collections.ReadOnly]
            public NativeArray<ulong> bendingTrianglePairArray;
            [Unity.Collections.ReadOnly]
            public NativeArray<float> bendingRestAngleOrVolumeArray;
            [Unity.Collections.ReadOnly]
            public NativeArray<sbyte> bendingSignOrVolumeArray;

            [NativeDisableParallelForRestriction]
            [NativeDisableContainerSafetyRestriction]
            public NativeArray<float3> stepBasicPositionBuffer;
            [NativeDisableParallelForRestriction]
            [NativeDisableContainerSafetyRestriction]
            public NativeArray<quaternion> stepBasicRotationBuffer;

            [NativeDisableParallelForRestriction]
            [NativeDisableContainerSafetyRestriction]
            public NativeArray<float3> tempVectorBufferA;
            [NativeDisableParallelForRestriction]
            [NativeDisableContainerSafetyRestriction]
            public NativeArray<float3> tempVectorBufferB;
            [NativeDisableParallelForRestriction]
            [NativeDisableContainerSafetyRestriction]
            public NativeArray<int> tempCountBuffer;
            [NativeDisableParallelForRestriction]
            [NativeDisableContainerSafetyRestriction]
            public NativeArray<float> tempFloatBufferA;
            [NativeDisableParallelForRestriction]
            [NativeDisableContainerSafetyRestriction]
            public NativeArray<quaternion> tempRotationBufferA;
            [NativeDisableParallelForRestriction]
            [NativeDisableContainerSafetyRestriction]
            public NativeArray<quaternion> tempRotationBufferB;

            public void Execute(int localIndex)
            {
                int teamId = batchNormalTeamList[localIndex];


                TeamManager.TeamData* teamPt = (TeamManager.TeamData*)teamDataArray.GetUnsafePtr();
                ClothParameters* paramPt = (ClothParameters*)parameterArray.GetUnsafeReadOnlyPtr();
                InertiaConstraint.CenterData* centerPt = (InertiaConstraint.CenterData*)centerDataArray.GetUnsafePtr();
                TeamWindData* windPt = (TeamWindData*)teamWindArray.GetUnsafePtr();

                ref var tdata = ref *(teamPt + teamId);
                ref var cdata = ref *(centerPt + teamId);
                ref var param = ref *(paramPt + teamId);
                ref var wdata = ref *(windPt + teamId);

                if (tdata.IsProcess == false)
                    return;
                if (tdata.ParticleCount == 0)
                    return;

                VirtualMeshManager.SimulationPreProxyMeshUpdate(
                    new DataChunk(0, tdata.proxyCommonChunk.dataLength),
                    teamId,
                    ref tdata,
                    attributes,
                    localPositions,
                    localNormals,
                    localTangents,
                    boneWeights,
                    skinBoneTransformIndices,
                    skinBoneBindPoses,
                    ref positions,
                    ref rotations,
                    transformLocalToWorldMatrixArray
                    );

                TeamManager.SimulationCalcCenterAndInertiaAndWind(
                    simulationDeltaTime,
                    teamId,
                    ref tdata,
                    ref cdata,
                    ref wdata,
                    ref param,
                    positions,
                    rotations,
                    vertexBindPoseRotations,
                    fixedArray,
                    transformPositionArray,
                    transformRotationArray,
                    transformScaleArray,
                    windZoneCount,
                    windDataArray
                    );

                SimulationPreTeamUpdate(
                    new DataChunk(0, tdata.particleChunk.dataLength),
                    ref tdata,
                    param,
                    cdata,
                    positions,
                    rotations,
                    vertexDepths,
                    ref nextPosArray,
                    ref oldPosArray,
                    ref oldRotArray,
                    ref basePosArray,
                    ref baseRotArray,
                    ref oldPositionArray,
                    ref oldRotationArray,
                    ref velocityPosArray,
                    ref dispPosArray,
                    ref velocityArray,
                    ref realVelocityArray,
                    ref frictionArray,
                    ref staticFrictionArray,
                    ref collisionNormalArray
                    );

                if (tdata.colliderCount > 0)
                {
                    ColliderManager.SimulationPreUpdate(
                        new DataChunk(0, tdata.colliderChunk.dataLength),
                        ref tdata,
                        ref cdata,
                        ref colliderFlagArray,
                        ref colliderCenterArray,
                        ref colliderFramePositions,
                        ref colliderFrameRotations,
                        ref colliderFrameScales,
                        ref colliderOldFramePositions,
                        ref colliderOldFrameRotations,
                        ref colliderNowPositions,
                        ref colliderNowRotations,
                        ref colliderOldPositions,
                        ref colliderOldRotations,
                        ref colliderMainColliderIndices,
                        ref transformPositionArray,
                        ref transformRotationArray,
                        ref transformScaleArray,
                        ref transformLocalPositionArray,
                        ref transformLocalRotationArray,
                        ref transformLocalScaleArray
                        );
                }

                for (int updateIndex = 0; updateIndex < tdata.updateCount; updateIndex++)
                {
                    TeamManager.SimulationStepTeamUpdate(
                        updateIndex,
                        simulationDeltaTime,
                        teamId,
                        ref tdata,
                        ref param,
                        ref cdata,
                        ref wdata
                    );

                    if (tdata.colliderCount > 0)
                    {
                        ColliderManager.SimulationStartStep(
                        ref tdata,
                        ref cdata,
                        ref colliderFlagArray,
                        ref colliderSizeArray,
                        ref colliderFramePositions,
                        ref colliderFrameRotations,
                        ref colliderFrameScales,
                        ref colliderOldFramePositions,
                        ref colliderOldFrameRotations,
                        ref colliderNowPositions,
                        ref colliderNowRotations,
                        ref colliderOldPositions,
                        ref colliderOldRotations,
                        ref colliderWorkDataArray
                        );
                    }

                    SimulationStepUpdateParticles(
                        new DataChunk(0, tdata.particleChunk.dataLength),
                        simulationPower,
                        simulationDeltaTime,
                        teamId,
                        ref tdata,
                        ref cdata,
                        ref param,
                        ref wdata,
                        ref windDataArray,
                        ref attributes,
                        ref depthArray,
                        ref positions,
                        ref rotations,
                        ref vertexRootIndices,
                        ref nextPosArray,
                        ref oldPosArray,
                        ref basePosArray,
                        ref baseRotArray,
                        ref oldPositionArray,
                        ref oldRotationArray,
                        ref velocityPosArray,
                        ref velocityArray,
                        ref frictionArray,
                        ref stepBasicPositionBuffer,
                        ref stepBasicRotationBuffer
                        );

                    SimulationStepUpdateBaseLinePose(
                        new DataChunk(0, tdata.baseLineChunk.dataLength),
                        ref tdata,
                        ref attributes,
                        ref vertexParentIndices,
                        ref baseLineStartDataIndices,
                        ref baseLineDataCounts,
                        ref baseLineData,
                        ref vertexLocalPositions,
                        ref vertexLocalRotations,
                        ref basePosArray,
                        ref baseRotArray,
                        ref stepBasicPositionBuffer,
                        ref stepBasicRotationBuffer
                        );

                    TetherConstraint.SolverConstraint(
                        new DataChunk(0, tdata.particleChunk.dataLength),
                        ref tdata,
                        ref param,
                        ref cdata,
                        ref attributes,
                        ref depthArray,
                        ref vertexRootIndices,
                        ref nextPosArray,
                        ref velocityPosArray,
                        ref frictionArray,
                        ref stepBasicPositionBuffer
                        );

                    DistanceConstraint.SolverConstraint(
                        new DataChunk(0, tdata.particleChunk.dataLength),
                        simulationPower,
                        ref tdata,
                        ref param,
                        ref attributes,
                        ref depthArray,
                        ref nextPosArray,
                        ref basePosArray,
                        ref velocityPosArray,
                        ref frictionArray,
                        ref distanceIndexArray,
                        ref distanceDataArray,
                        ref distanceDistanceArray
                        );

                    AngleConstraint.SolverConstraint(
                        new DataChunk(0, tdata.baseLineChunk.dataLength),
                        simulationPower,
                        ref tdata,
                        ref param,
                        ref attributes,
                        ref depthArray,
                        ref vertexParentIndices,
                        ref baseLineStartDataIndices,
                        ref baseLineDataCounts,
                        ref baseLineData,
                        ref nextPosArray,
                        ref velocityPosArray,
                        ref frictionArray,
                        ref stepBasicPositionBuffer,
                        ref stepBasicRotationBuffer,
                        ref tempFloatBufferA,
                        ref tempVectorBufferA,
                        ref tempRotationBufferA,
                        ref tempRotationBufferB,
                        ref tempVectorBufferB
                        );

                    SimulationClearTempBuffer(
                        new DataChunk(0, tdata.particleChunk.dataLength),
                        ref tdata,
                        ref tempVectorBufferA,
                        ref tempVectorBufferB,
                        ref tempCountBuffer,
                        ref tempFloatBufferA
                        );

                    TriangleBendingConstraint.SolverConstraint(
                        new DataChunk(0, tdata.bendingPairChunk.dataLength),
                        simulationPower,
                        ref tdata,
                        ref param,
                        ref attributes,
                        ref depthArray,
                        ref nextPosArray,
                        ref frictionArray,
                        ref bendingTrianglePairArray,
                        ref bendingRestAngleOrVolumeArray,
                        ref bendingSignOrVolumeArray,
                        ref tempVectorBufferA,
                        ref tempCountBuffer
                        );

                    TriangleBendingConstraint.SumConstraint(
                        new DataChunk(0, tdata.particleChunk.dataLength),
                        ref tdata,
                        ref param,
                        ref attributes,
                        ref nextPosArray,
                        ref tempVectorBufferA,
                        ref tempCountBuffer
                        );

                    if (param.colliderCollisionConstraint.mode == ColliderCollisionConstraint.Mode.Point)
                    {
                        ColliderCollisionConstraint.SolverPointConstraint(
                            new DataChunk(0, tdata.particleChunk.dataLength),
                            ref tdata,
                            ref param,
                            ref attributes,
                            ref depthArray,
                            ref nextPosArray,
                            ref frictionArray,
                            ref collisionNormalArray,
                            ref velocityPosArray,
                            ref basePosArray,
                            ref colliderFlagArray,
                            ref colliderWorkDataArray
                            );
                    }
                    else if (param.colliderCollisionConstraint.mode == ColliderCollisionConstraint.Mode.Edge)
                    {
                        ColliderCollisionConstraint.SolverEdgeConstraint(
                            new DataChunk(0, tdata.proxyEdgeChunk.dataLength),
                            ref tdata,
                            ref param,
                            ref attributes,
                            ref depthArray,
                            ref edges,
                            ref nextPosArray,
                            ref colliderFlagArray,
                            ref colliderWorkDataArray,
                            ref tempVectorBufferA,
                            ref tempVectorBufferB,
                            ref tempCountBuffer,
                            ref tempFloatBufferA
                            );
                        ColliderCollisionConstraint.SumEdgeConstraint(
                            new DataChunk(0, tdata.particleChunk.dataLength),
                            ref tdata,
                            ref param,
                            ref nextPosArray,
                            ref frictionArray,
                            ref collisionNormalArray,
                            ref tempVectorBufferA,
                            ref tempVectorBufferB,
                            ref tempCountBuffer,
                            ref tempFloatBufferA
                            );
                    }

                    DistanceConstraint.SolverConstraint(
                        new DataChunk(0, tdata.particleChunk.dataLength),
                        simulationPower,
                        ref tdata,
                        ref param,
                        ref attributes,
                        ref depthArray,
                        ref nextPosArray,
                        ref basePosArray,
                        ref velocityPosArray,
                        ref frictionArray,
                        ref distanceIndexArray,
                        ref distanceDataArray,
                        ref distanceDistanceArray
                        );

                    MotionConstraint.SolverConstraint(
                        new DataChunk(0, tdata.particleChunk.dataLength),
                        ref tdata,
                        ref param,
                        ref attributes,
                        ref depthArray,
                        ref basePosArray,
                        ref baseRotArray,
                        ref nextPosArray,
                        ref velocityPosArray,
                        ref frictionArray,
                        ref collisionNormalArray
                        );

                    SimulationStepPostTeam(
                        new DataChunk(0, tdata.particleChunk.dataLength),
                        simulationDeltaTime,
                        teamId,
                        ref tdata,
                        ref cdata,
                        ref param,
                        ref attributes,
                        ref depthArray,
                        ref oldPosArray,
                        ref velocityArray,
                        ref nextPosArray,
                        ref velocityPosArray,
                        ref frictionArray,
                        ref staticFrictionArray,
                        ref collisionNormalArray,
                        ref realVelocityArray
                        );

                    ColliderManager.SimulationEndStep(
                        new DataChunk(0, tdata.colliderChunk.dataLength),
                        ref tdata,
                        ref colliderNowPositions,
                        ref colliderNowRotations,
                        ref colliderOldPositions,
                        ref colliderOldRotations
                        );
                }

                SimulationCalcDisplayPosition(
                    new DataChunk(0, tdata.particleChunk.dataLength),
                    simulationDeltaTime,
                    ref tdata,
                    ref oldPosArray,
                    ref realVelocityArray,
                    ref oldPositionArray,
                    ref oldRotationArray,
                    ref dispPosArray,
                    ref attributes,
                    ref positions,
                    ref rotations,
                    ref vertexRootIndices

                );

                VirtualMeshManager.SimulationPostProxyMeshUpdateLine(
                    new DataChunk(0, tdata.baseLineChunk.dataLength),
                    ref tdata,
                    ref param,
                    ref attributes,
                    ref positions,
                    ref rotations,
                    ref vertexLocalPositions,
                    ref vertexLocalRotations,
                    ref vertexChildIndexArray,
                    ref vertexChildDataArray,
                    ref baseLineFlags,
                    ref baseLineStartDataIndices,
                    ref baseLineDataCounts,
                    ref baseLineData
                    );
                VirtualMeshManager.SimulationPostProxyMeshUpdateTriangle(
                    new DataChunk(0, tdata.proxyTriangleChunk.dataLength),
                    ref tdata,
                    ref positions,
                    ref triangles,
                    ref triangleNormals,
                    ref triangleTangents,
                    ref uvs
                    );
                VirtualMeshManager.SimulationPostProxyMeshUpdateTriangleSum(
                    new DataChunk(0, tdata.proxyCommonChunk.dataLength),
                    ref tdata,
                    ref rotations,
                    ref triangleNormals,
                    ref triangleTangents,
                    ref vertexToTriangles,
                    ref normalAdjustmentRotations
                    );
                VirtualMeshManager.SimulationPostProxyMeshUpdateWorldTransform(
                    new DataChunk(0, tdata.proxyCommonChunk.dataLength),
                    ref tdata,
                    ref positions,
                    ref rotations,
                    ref vertexToTransformRotations,
                    ref transformPositionArray,
                    ref transformRotationArray
                    );
                VirtualMeshManager.SimulationPostProxyMeshUpdateLocalTransform(
                    ref tdata,
                    ref attributes,
                    ref vertexParentIndices,
                    ref transformPositionArray,
                    ref transformRotationArray,
                    ref transformScaleArray,
                    ref transformLocalPositionArray,
                    ref transformLocalRotationArray
                    );

                ColliderManager.SimulationPostUpdate(
                    ref tdata,
                    ref colliderFramePositions,
                    ref colliderFrameRotations,
                    ref colliderOldFramePositions,
                    ref colliderOldFrameRotations
                    );

                TeamManager.SimulationPostTeamUpdate(
                    ref tdata,
                    ref cdata
                    );
            }
        }

        static void SimulationPreTeamUpdate(
            DataChunk chunk,
            ref TeamManager.TeamData tdata,
            in ClothParameters param,
            in InertiaConstraint.CenterData cdata,
            in NativeArray<float3> positions,
            in NativeArray<quaternion> rotations,
            in NativeArray<float> vertexDepths,
            ref NativeArray<float3> nextPosArray,
            ref NativeArray<float3> oldPosArray,
            ref NativeArray<quaternion> oldRotArray,
            ref NativeArray<float3> basePosArray,
            ref NativeArray<quaternion> baseRotArray,
            ref NativeArray<float3> oldPositionArray,
            ref NativeArray<quaternion> oldRotationArray,
            ref NativeArray<float3> velocityPosArray,
            ref NativeArray<float3> dispPosArray,
            ref NativeArray<float3> velocityArray,
            ref NativeArray<float3> realVelocityArray,
            ref NativeArray<float> frictionArray,
            ref NativeArray<float> staticFrictionArray,
            ref NativeArray<float3> collisionNormalArray
            )
        {
            var pc = tdata.particleChunk;
            int pindex = pc.startIndex + chunk.startIndex;
            int vindex = tdata.proxyCommonChunk.startIndex + chunk.startIndex;
            if (tdata.IsReset)
            {
                for (int i = 0; i < chunk.dataLength; i++, pindex++, vindex++)
                {
                    var pos = positions[vindex];
                    var rot = rotations[vindex];

                    nextPosArray[pindex] = pos;
                    oldPosArray[pindex] = pos;
                    oldRotArray[pindex] = rot;
                    basePosArray[pindex] = pos;
                    baseRotArray[pindex] = rot;
                    oldPositionArray[pindex] = pos;
                    oldRotationArray[pindex] = rot;
                    velocityPosArray[pindex] = pos;
                    dispPosArray[pindex] = pos;
                    velocityArray[pindex] = 0;
                    realVelocityArray[pindex] = 0;
                    frictionArray[pindex] = 0;
                    staticFrictionArray[pindex] = 0;
                    collisionNormalArray[pindex] = 0;
                }
            }
            else if (tdata.IsInertiaShift || tdata.IsNegativeScaleTeleport)
            {
                for (int i = 0; i < chunk.dataLength; i++, pindex++, vindex++)
                {
                    var oldPos = oldPosArray[pindex];
                    var oldRot = oldRotArray[pindex];
                    var oldPosition = oldPositionArray[pindex];
                    var oldRotation = oldRotationArray[pindex];
                    var dispPos = dispPosArray[pindex];
                    var velocity = velocityArray[pindex];
                    var realVelocity = realVelocityArray[pindex];

                    if (tdata.IsNegativeScaleTeleport)
                    {
                        float4x4 negativeM = cdata.negativeScaleMatrix;

                        oldPos = MathUtility.TransformPoint(oldPos, negativeM);
                        oldRot = MathUtility.TransformRotation(oldRot, negativeM, 1);

                        oldPosition = MathUtility.TransformPoint(oldPosition, negativeM);
                        oldRotation = MathUtility.TransformRotation(oldRotation, negativeM, 1);

                        dispPos = MathUtility.TransformPoint(dispPos, negativeM);

                        velocity = MathUtility.TransformVector(velocity, negativeM);
                        realVelocity = MathUtility.TransformVector(realVelocity, negativeM);
                    }

                    if (tdata.IsInertiaShift)
                    {

                        oldPos = MathUtility.ShiftPosition(oldPos, cdata.oldComponentWorldPosition, cdata.frameComponentShiftVector, cdata.frameComponentShiftRotation);
                        oldRot = math.mul(cdata.frameComponentShiftRotation, oldRot);

                        oldPosition = MathUtility.ShiftPosition(oldPosition, cdata.oldComponentWorldPosition, cdata.frameComponentShiftVector, cdata.frameComponentShiftRotation);
                        oldRotation = math.mul(cdata.frameComponentShiftRotation, oldRotation);

                        dispPos = MathUtility.ShiftPosition(dispPos, cdata.oldComponentWorldPosition, cdata.frameComponentShiftVector, cdata.frameComponentShiftRotation);

                        velocity = math.mul(cdata.frameComponentShiftRotation, velocity);
                        realVelocity = math.mul(cdata.frameComponentShiftRotation, realVelocity);
                    }

                    oldPosArray[pindex] = oldPos;
                    oldRotArray[pindex] = oldRot;
                    oldPositionArray[pindex] = oldPosition;
                    oldRotationArray[pindex] = oldRotation;
                    dispPosArray[pindex] = dispPos;
                    velocityArray[pindex] = velocity;
                    realVelocityArray[pindex] = realVelocity;
                }
            }
        }

        static float3 WindBatchJob(
            int teamId,
            in WindParams windParams,
            int vindex,
            int pindex,
            float depth,
            ref NativeArray<int> vertexRootIndices,
            ref TeamWindData teamWindData,
            ref NativeArray<WindManager.WindData> windDataArray,
            ref NativeArray<float> frictionArray
            )
        {
            float3 windForce = 0;

            int rootIndex = vertexRootIndices[vindex];
            float3 windPos = (teamId + 1) * 4.19230645f + (rootIndex * 0.0023963f * (1.0f - windParams.synchronization) * 100);

            int cnt = teamWindData.ZoneCount;
            for (int i = 0; i < cnt; i++)
            {
                var windInfo = teamWindData.windZoneList[i];
                var windData = windDataArray[windInfo.windId];
                windForce += WindForceBlendBatchJob(windInfo, windParams, windPos, windData.turbulence);
            }

#if true
            if (windParams.movingWind > 0.01f)
            {
                windForce += WindForceBlendBatchJob(teamWindData.movingWind, windParams, windPos, 1.0f);
            }
#endif


            float influence = windParams.influence;

            float friction = frictionArray[pindex];
            influence *= (1.0f - friction);

            float depthScale = depth * depth;
            influence *= math.lerp(1.0f, depthScale, windParams.depthWeight);

            windForce *= influence;


            return windForce;
        }

        static void SimulationStepUpdateParticles(
            DataChunk chunk,
            float4 simulationPower,
            float simulationDeltaTime,
            int teamId,
            ref TeamManager.TeamData tdata,
            ref InertiaConstraint.CenterData cdata,
            ref ClothParameters param,
            ref TeamWindData wdata,
            ref NativeArray<WindManager.WindData> windDataArray,
            ref NativeArray<VertexAttribute> attributes,
            ref NativeArray<float> depthArray,
            ref NativeArray<float3> positions,
            ref NativeArray<quaternion> rotations,
            ref NativeArray<int> vertexRootIndices,
            ref NativeArray<float3> nextPosArray,
            ref NativeArray<float3> oldPosArray,
            ref NativeArray<float3> basePosArray,
            ref NativeArray<quaternion> baseRotArray,
            ref NativeArray<float3> oldPositionArray,
            ref NativeArray<quaternion> oldRotationArray,
            ref NativeArray<float3> velocityPosArray,
            ref NativeArray<float3> velocityArray,
            ref NativeArray<float> frictionArray,
            ref NativeArray<float3> stepBasicPositionBuffer,
            ref NativeArray<quaternion> stepBasicRotationBuffer
            )
        {
            int pindex = tdata.particleChunk.startIndex + chunk.startIndex;
            int vindex = tdata.proxyCommonChunk.startIndex + chunk.startIndex;
            for (int i = 0; i < chunk.dataLength; i++, pindex++, vindex++)
            {
                var attr = attributes[vindex];
                float depth = depthArray[vindex];
                var oldPos = oldPosArray[pindex];

                var nextPos = oldPos;
                var velocityPos = oldPos;

                var oldPosition = oldPositionArray[pindex];
                var oldRotation = oldRotationArray[pindex];
                var position = positions[vindex];
                var rotation = rotations[vindex];

                float3 basePos = math.lerp(oldPosition, position, tdata.frameInterpolation);
                quaternion baseRot = math.slerp(oldRotation, rotation, tdata.frameInterpolation);
                baseRot = math.normalize(baseRot);
                basePosArray[pindex] = basePos;
                baseRotArray[pindex] = baseRot;

                stepBasicPositionBuffer[pindex] = basePos;
                stepBasicRotationBuffer[pindex] = baseRot;

                if (attr.IsMove() || tdata.IsSpring)
                {

                    var velocity = velocityArray[pindex];

#if true
                    float3 inertiaVector = cdata.inertiaVector;
                    quaternion inertiaRotation = cdata.inertiaRotation;

                    float inertiaDepth = param.inertiaConstraint.depthInertia * (1.0f - depth * depth);
                    inertiaVector = math.lerp(inertiaVector, cdata.stepVector, inertiaDepth);
                    inertiaRotation = math.slerp(inertiaRotation, cdata.stepRotation, inertiaDepth);

                    float3 lpos = oldPos - cdata.oldWorldPosition;
                    lpos = math.mul(inertiaRotation, lpos);
                    lpos += inertiaVector;
                    float3 wpos = cdata.oldWorldPosition + lpos;
                    var inertiaOffset = wpos - nextPos;

                    nextPos = wpos;

                    velocityPos += inertiaOffset;

                    velocity = math.mul(inertiaRotation, velocity);
#endif

                    velocity *= tdata.velocityWeight;

                    float damping = param.dampingCurveData.MC2EvaluateCurveClamp01(depth);
                    velocity *= math.saturate(1.0f - damping * simulationPower.z);

                    float3 force = 0;

                    float3 gforce = param.worldGravityDirection * (param.gravity * tdata.gravityRatio);
                    force += gforce;

                    float3 exForce = 0;
                    float mass = MathUtility.CalcMass(depth);
                    switch (tdata.forceMode)
                    {
                        case ClothForceMode.VelocityAdd:
                            exForce = tdata.impactForce / mass;
                            break;
                        case ClothForceMode.VelocityAddWithoutDepth:
                            exForce = tdata.impactForce;
                            break;
                        case ClothForceMode.VelocityChange:
                            exForce = tdata.impactForce / mass;
                            velocity = 0;
                            break;
                        case ClothForceMode.VelocityChangeWithoutDepth:
                            exForce = tdata.impactForce;
                            velocity = 0;
                            break;
                    }
                    force += exForce;

                    force += WindBatchJob(
                        teamId,
                        param.wind,
                        vindex,
                        pindex,
                        depth,
                        ref vertexRootIndices,
                        ref wdata,
                        ref windDataArray,
                        ref frictionArray
                        );

                    force *= tdata.scaleRatio;

                    velocity += force * simulationDeltaTime;

                    nextPos += velocity * simulationDeltaTime;
                }
                else
                {
                    nextPos = basePos;
                    velocityPos = basePos;
                }

                if (tdata.IsSpring && attr.IsFixed())
                {
                    SpringBatchJob(param.springConstraint, param.normalAxis, ref nextPos, basePos, baseRot, (tdata.time + pindex * 49.6198f) * 2.4512f + math.csum(nextPos), tdata.scaleRatio);
                }

                velocityPosArray[pindex] = velocityPos;

                nextPosArray[pindex] = nextPos;
            }
        }

        static void SpringBatchJob(
            in SpringConstraint.SpringConstraintParams springParams,
            ClothNormalAxis normalAxis,
            ref float3 nextPos,
            in float3 basePos,
            in quaternion baseRot,
            float noiseTime,
            float scaleRatio
            )
        {
            var v = nextPos - basePos;
            float3 dir = math.up();
            switch (normalAxis)
            {
                case ClothNormalAxis.Right:
                    dir = math.right();
                    break;
                case ClothNormalAxis.Up:
                    dir = math.up();
                    break;
                case ClothNormalAxis.Forward:
                    dir = math.forward();
                    break;
                case ClothNormalAxis.InverseRight:
                    dir = -math.right();
                    break;
                case ClothNormalAxis.InverseUp:
                    dir = -math.up();
                    break;
                case ClothNormalAxis.InverseForward:
                    dir = -math.forward();
                    break;
            }
            dir = math.mul(baseRot, dir);
            float limitDistance = springParams.limitDistance * scaleRatio;

            if (limitDistance > 1e-08f)
            {
                var len = math.length(v);
                if (len > limitDistance)
                {
                    v *= (limitDistance / len);
                }

                if (springParams.normalLimitRatio < 1.0f)
                {
                    float ylen = math.dot(dir, v);
                    float3 vx = v - dir * ylen;
                    float xlen = math.length(vx);
                    float t = xlen / limitDistance;
                    float y = math.cos(math.asin(t));
                    y *= limitDistance * springParams.normalLimitRatio;

                    if (math.abs(ylen) > y)
                    {
                        v -= (math.abs(ylen) - y) * math.sign(ylen) * dir;
                    }
                }
            }
            else
            {
                v = float3.zero;
            }

            float power = springParams.springPower;

            if (springParams.springNoise > 0.0f)
            {
                float noise = math.sin(noiseTime);
                noise *= springParams.springNoise * 0.6f;
                power = math.max(power + power * noise, 0.0f);
            }

            v -= v * power;
            nextPos = basePos + v;
        }

        static void SimulationStepUpdateBaseLinePose(
            DataChunk chunk,
            ref TeamManager.TeamData tdata,
            ref NativeArray<VertexAttribute> attributes,
            ref NativeArray<int> vertexParentIndices,
            ref NativeArray<ushort> baseLineStartDataIndices,
            ref NativeArray<ushort> baseLineDataCounts,
            ref NativeArray<ushort> baseLineData,
            ref NativeArray<float3> vertexLocalPositions,
            ref NativeArray<quaternion> vertexLocalRotations,
            ref NativeArray<float3> basePosArray,
            ref NativeArray<quaternion> baseRotArray,
            ref NativeArray<float3> stepBasicPositionBuffer,
            ref NativeArray<quaternion> stepBasicRotationBuffer
            )
        {
            float blendRatio = tdata.animationPoseRatio;
            if (blendRatio <= 0.99f)
            {
                int b_datastart = tdata.baseLineDataChunk.startIndex;
                int p_start = tdata.particleChunk.startIndex;
                int v_start = tdata.proxyCommonChunk.startIndex;

                float3 scl = tdata.initScale * tdata.scaleRatio;

                int bindex = tdata.baseLineChunk.startIndex + chunk.startIndex;
                for (int k = 0; k < chunk.dataLength; k++, bindex++)
                {
                    int b_start = baseLineStartDataIndices[bindex];
                    int b_cnt = baseLineDataCounts[bindex];
                    int b_dataindex = b_start + b_datastart;
                    {
                        for (int i = 0; i < b_cnt; i++, b_dataindex++)
                        {
                            int l_index = baseLineData[b_dataindex];
                            int pindex = p_start + l_index;
                            int vindex = v_start + l_index;

                            int p_index = vertexParentIndices[vindex];
                            int p_pindex = p_index + p_start;

                            var attr = attributes[vindex];
                            if (attr.IsMove() && p_index >= 0)
                            {
                                var lpos = vertexLocalPositions[vindex];
                                var lrot = vertexLocalRotations[vindex];
                                var ppos = stepBasicPositionBuffer[p_pindex];
                                var prot = stepBasicRotationBuffer[p_pindex];

                                lpos *= tdata.negativeScaleDirection;
                                lrot = lrot.value * tdata.negativeScaleQuaternionValue;

                                stepBasicPositionBuffer[pindex] = math.mul(prot, lpos * scl) + ppos;
                                stepBasicRotationBuffer[pindex] = math.mul(prot, lrot);
                            }
                            else
                            {
                                var prot = stepBasicRotationBuffer[pindex];
                                var lw = float4x4.TRS(0, prot, tdata.negativeScaleDirection);
                                quaternion rot = MathUtility.ToRotation(lw.c1.xyz, lw.c2.xyz);
                                stepBasicRotationBuffer[pindex] = rot;
                            }
                        }
                    }

                    if (blendRatio > Define.System.Epsilon)
                    {
                        b_dataindex = b_start + b_datastart;
                        for (int i = 0; i < b_cnt; i++, b_dataindex++)
                        {
                            int l_index = baseLineData[b_dataindex];
                            int pindex = p_start + l_index;

                            var bpos = basePosArray[pindex];
                            var brot = baseRotArray[pindex];

                            stepBasicPositionBuffer[pindex] = math.lerp(stepBasicPositionBuffer[pindex], bpos, blendRatio);
                            stepBasicRotationBuffer[pindex] = math.slerp(stepBasicRotationBuffer[pindex], brot, blendRatio);
                        }
                    }
                }
            }
        }

        static float3 WindForceBlendBatchJob(
            in TeamWindInfo windInfo,
            in WindParams windParams,
            in float3 windPos,
            float windTurbulence
            )
        {
            float windMain = windInfo.main;
            if (windMain < 0.01f)
                return 0;


            float mainRatio = windMain / Define.System.WindBaseSpeed;

            var sinPos = windPos + windInfo.time * 10.0f;
            float2 sinXY = math.sin(sinPos.xy);

            var noisePos = windPos + windInfo.time * 2.3132f;
            float2 noiseXY = new float2(noise.cnoise(noisePos.xy), noise.cnoise(noisePos.yx));
            noiseXY *= 2.3f;

            float2 waveXY = math.lerp(sinXY, noiseXY, windParams.blend);

            windTurbulence *= windParams.turbulence;

            const float rangAng = 45.0f;
            var ang = math.radians(waveXY * rangAng);
            ang.y *= math.lerp(0.1f, 0.5f, windParams.blend);
            ang *= windTurbulence;
            var rq = quaternion.Euler(ang.x, ang.y, 0.0f);
            var dirq = MathUtility.AxisQuaternion(windInfo.direction);
            float3 wdir = math.forward(math.mul(dirq, rq));

            float mainScale = math.saturate(1.0f - mainRatio * 1.0f);
            float mainWave = math.unlerp(-1.0f, 1.0f, waveXY.x);
            mainWave *= mainScale * windTurbulence;
            windMain -= windMain * mainWave;

            float3 windForce = wdir * windMain;

            return windForce;
        }

        static void SimulationStepPostTeam(
            DataChunk chunk,
            float simulationDeltaTime,
            int teamId,
            ref TeamManager.TeamData tdata,
            ref InertiaConstraint.CenterData cdata,
            ref ClothParameters param,
            ref NativeArray<VertexAttribute> attributes,
            ref NativeArray<float> depthArray,
            ref NativeArray<float3> oldPosArray,
            ref NativeArray<float3> velocityArray,
            ref NativeArray<float3> nextPosArray,
            ref NativeArray<float3> velocityPosArray,
            ref NativeArray<float> frictionArray,
            ref NativeArray<float> staticFrictionArray,
            ref NativeArray<float3> collisionNormalArray,
            ref NativeArray<float3> realVelocityArray
            )
        {
            int pindex = tdata.particleChunk.startIndex + chunk.startIndex;
            int vindex = tdata.proxyCommonChunk.startIndex + chunk.startIndex;
            for (int k = 0; k < chunk.dataLength; k++, pindex++, vindex++)
            {
                var attr = attributes[vindex];
                var depth = depthArray[vindex];
                var nextPos = nextPosArray[pindex];
                var oldPos = oldPosArray[pindex];

                if (attr.IsMove() || tdata.IsSpring)
                {
                    var velocityOldPos = velocityPosArray[pindex];

#if true
                    float friction = frictionArray[pindex];
                    float3 cn = collisionNormalArray[pindex];
                    bool isCollision = math.lengthsq(cn) > Define.System.Epsilon && friction > Define.System.Epsilon;
                    float staticFrictionParam = param.colliderCollisionConstraint.staticFriction * tdata.scaleRatio;
                    float dynamicFrictionParam = param.colliderCollisionConstraint.dynamicFriction;
#endif

#if true
                    float staticFriction = staticFrictionArray[pindex];
                    if (isCollision && staticFrictionParam > 0.0f)
                    {
                        var v = nextPos - oldPos;
                        var tanv = v - MathUtility.Project(v, cn);
                        float tangentVelocity = math.length(tanv) / simulationDeltaTime;

                        if (tangentVelocity < staticFrictionParam)
                        {
                            staticFriction = math.saturate(staticFriction + 0.04f);
                        }
                        else
                        {
                            var vel = tangentVelocity - staticFrictionParam;
                            var value = math.max(vel / 0.2f, 0.05f);
                            staticFriction = math.saturate(staticFriction - value);
                        }

                        tanv *= staticFriction;
                        nextPos -= tanv;
                        velocityOldPos -= tanv;
                    }
                    else
                    {
                        staticFriction = math.saturate(staticFriction - 0.05f);
                    }
                    staticFrictionArray[pindex] = staticFriction;
#endif

                    float3 velocity = (nextPos - velocityOldPos) / simulationDeltaTime;
                    float sqVel = math.lengthsq(velocity);
                    float3 normalVelocity = sqVel > Define.System.Epsilon ? math.normalize(velocity) : 0;

#if true
                    if (isCollision && dynamicFrictionParam > 0.0f && sqVel >= Define.System.Epsilon)
                    {
                        float dot = math.dot(cn, normalVelocity);
                        dot = 0.5f + 0.5f * dot;
                        dot *= dot;
                        dot = 1.0f - dot;
                        velocity -= velocity * (dot * math.saturate(friction * dynamicFrictionParam));
                    }

                    friction *= Define.System.FrictionDampingRate;
                    frictionArray[pindex] = friction;
#endif

#if true
                    if (param.inertiaConstraint.particleSpeedLimit >= 0.0f)
                    {
                        velocity = MathUtility.ClampVector(velocity, param.inertiaConstraint.particleSpeedLimit * tdata.scaleRatio);
                    }
#endif
#if true
                    if (cdata.angularVelocity > Define.System.Epsilon && param.inertiaConstraint.centrifualAcceleration > Define.System.Epsilon && sqVel >= Define.System.Epsilon)
                    {
                        var lpos = nextPos - cdata.nowWorldPosition;

                        var v = MathUtility.ProjectOnPlane(lpos, cdata.rotationAxis);
                        var r = math.length(v);
                        if (r > Define.System.Epsilon)
                        {
                            float3 n = v / r;

                            float w = cdata.angularVelocity;

                            float m = 1.0f + (1.0f - depth);

                            var f = m * w * w * r;

                            float3 u = math.normalize(math.cross(cdata.rotationAxis, n));
                            f *= math.saturate(math.dot(normalVelocity, u));

                            velocity += n * (f * param.inertiaConstraint.centrifualAcceleration * 0.02f);
                        }
                    }
#endif
                    velocity *= tdata.velocityWeight;

                    velocityArray[pindex] = velocity;
                }

                float3 realVelocity = (nextPos - oldPos) / simulationDeltaTime;
                realVelocityArray[pindex] = realVelocity;

                oldPosArray[pindex] = nextPos;
            }
        }

        static void SimulationCalcDisplayPosition(
            DataChunk chunk,
            float simulationDeltaTime,
            ref TeamManager.TeamData tdata,
            ref NativeArray<float3> oldPosArray,
            ref NativeArray<float3> realVelocityArray,
            ref NativeArray<float3> oldPositionArray,
            ref NativeArray<quaternion> oldRotationArray,
            ref NativeArray<float3> dispPosArray,
            ref NativeArray<VertexAttribute> attributes,
            ref NativeArray<float3> positions,
            ref NativeArray<quaternion> rotations,
            ref NativeArray<int> vertexRootIndices
        )
        {
            int pindex = tdata.particleChunk.startIndex + chunk.startIndex;
            int v_start = tdata.proxyCommonChunk.startIndex;
            int vindex = v_start + chunk.startIndex;
            for (int k = 0; k < chunk.dataLength; k++, pindex++, vindex++)
            {
                var attr = attributes[vindex];

                var pos = positions[vindex];
                var rot = rotations[vindex];

                if (attr.IsMove() || tdata.IsSpring)
                {
                    var dpos = oldPosArray[pindex];

#if !MC2_DISABLE_FUTURE
                    float3 velocity = realVelocityArray[pindex] * simulationDeltaTime;
                    float3 fpos = dpos + velocity;
                    float interval = (tdata.nowUpdateTime + simulationDeltaTime) - tdata.oldTime;
                    float t = interval > 0.0f ? (tdata.time - tdata.oldTime) / interval : 0.0f;
                    fpos = math.lerp(dispPosArray[pindex], fpos, t);
                    int rootIndex = vertexRootIndices[vindex];
                    if (rootIndex >= 0)
                    {
                        var rootPos = positions[v_start + rootIndex];
                        float originalDist = math.distance(rootPos, pos);
                        float clampDist = originalDist * Define.System.MaxDistanceRatioFutuerPrediction;
                        var v = fpos - rootPos;
                        v = MathUtility.ClampVector(v, clampDist);
                        fpos = rootPos + v;
                    }

                    dpos = fpos;
#endif

                    var dispPos = dpos;

                    dispPosArray[pindex] = dispPos;

                    var vpos = math.lerp(positions[vindex], dispPos, tdata.blendWeight);

                    positions[vindex] = vpos;
                }
                else
                {
                    var dispPos = positions[vindex];
                    dispPosArray[pindex] = dispPos;
                }

                if (tdata.IsRunning)
                {
                    oldPositionArray[pindex] = pos;
                    oldRotationArray[pindex] = rot;
                }

                if (tdata.IsNegativeScale)
                {
                    var lw = float4x4.TRS(0, rot, tdata.negativeScaleDirection);
                    rot = MathUtility.ToRotation(lw.c1.xyz, lw.c2.xyz);
                    rotations[vindex] = rot;
                }
            }
        }

        unsafe static void SimulationClearTempBuffer(
            DataChunk chunk,
            ref TeamManager.TeamData tdata,
            ref NativeArray<float3> tempVectorBufferA,
            ref NativeArray<float3> tempVectorBufferB,
            ref NativeArray<int> tempCountBuffer,
            ref NativeArray<float> tempFloatBufferA
            )
        {
            int pindex = tdata.particleChunk.startIndex + chunk.startIndex;
            for (int i = 0; i < chunk.dataLength; i++, pindex++)
            {
                tempVectorBufferA[pindex] = 0;
                tempVectorBufferB[pindex] = 0;
                tempCountBuffer[pindex] = 0;
                tempFloatBufferA[pindex] = 0;
            }
        }
    }
}

