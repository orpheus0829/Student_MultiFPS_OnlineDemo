// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using System.Text;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace MagicaCloth2
{
    public partial class SimulationManager : IManager, IValid
    {
        public ExNativeArray<short> teamIdArray;

        public ExNativeArray<float3> nextPosArray;

        public ExNativeArray<float3> oldPosArray;

        public ExNativeArray<quaternion> oldRotArray;

        public ExNativeArray<float3> basePosArray;

        public ExNativeArray<quaternion> baseRotArray;

        public ExNativeArray<float3> oldPositionArray;

        public ExNativeArray<quaternion> oldRotationArray;

        public ExNativeArray<float3> velocityPosArray;

        public ExNativeArray<float3> dispPosArray;

        public ExNativeArray<float3> velocityArray;

        public ExNativeArray<float3> realVelocityArray;

        public ExNativeArray<float> frictionArray;

        public ExNativeArray<float> staticFrictionArray;

        public ExNativeArray<float3> collisionNormalArray;

        public int ParticleCount => nextPosArray?.Count ?? 0;

        public DistanceConstraint distanceConstraint;
        public TriangleBendingConstraint bendingConstraint;
        public TetherConstraint tetherConstraint;
        public AngleConstraint angleConstraint;
        public InertiaConstraint inertiaConstraint;
        public ColliderCollisionConstraint colliderCollisionConstraint;
        public MotionConstraint motionConstraint;
        public SelfCollisionConstraint selfCollisionConstraint;

        public NativeArray<float3> stepBasicPositionBuffer;

        public NativeArray<quaternion> stepBasicRotationBuffer;

        internal NativeArray<float3> tempVectorBufferA;
        internal NativeArray<float3> tempVectorBufferB;
        internal NativeArray<int> tempCountBuffer;
        internal NativeArray<float> tempFloatBufferA;
        internal NativeArray<quaternion> tempRotationBufferA;
        internal NativeArray<quaternion> tempRotationBufferB;

        internal int SimulationStepCount { get; private set; }

        internal int WorkerCount => Unity.Jobs.LowLevel.Unsafe.JobsUtility.JobWorkerCount;

        internal int splitProxyMeshVertexCount = Define.System.SplitProxyMeshVertexCount;

        bool isValid = false;

        public void Dispose()
        {
            isValid = false;

            teamIdArray?.Dispose();
            nextPosArray?.Dispose();
            oldPosArray?.Dispose();
            oldRotArray?.Dispose();
            basePosArray?.Dispose();
            baseRotArray?.Dispose();
            oldPositionArray?.Dispose();
            oldRotationArray?.Dispose();
            velocityPosArray?.Dispose();
            dispPosArray?.Dispose();
            velocityArray?.Dispose();
            realVelocityArray?.Dispose();
            frictionArray?.Dispose();
            staticFrictionArray?.Dispose();
            collisionNormalArray?.Dispose();

            teamIdArray = null;
            nextPosArray = null;
            oldPosArray = null;
            oldRotArray = null;
            basePosArray = null;
            baseRotArray = null;
            oldPositionArray = null;
            oldRotationArray = null;
            velocityPosArray = null;
            dispPosArray = null;
            velocityArray = null;
            realVelocityArray = null;
            frictionArray = null;
            staticFrictionArray = null;
            collisionNormalArray = null;

            if (stepBasicPositionBuffer.IsCreated)
                stepBasicPositionBuffer.Dispose();
            if (stepBasicRotationBuffer.IsCreated)
                stepBasicRotationBuffer.Dispose();
            if (tempVectorBufferA.IsCreated)
                tempVectorBufferA.Dispose();
            if (tempVectorBufferB.IsCreated)
                tempVectorBufferB.Dispose();
            if (tempCountBuffer.IsCreated)
                tempCountBuffer.Dispose();
            if (tempFloatBufferA.IsCreated)
                tempFloatBufferA.Dispose();
            if (tempRotationBufferA.IsCreated)
                tempRotationBufferA.Dispose();
            if (tempRotationBufferB.IsCreated)
                tempRotationBufferB.Dispose();

            distanceConstraint?.Dispose();
            bendingConstraint?.Dispose();
            tetherConstraint?.Dispose();
            angleConstraint?.Dispose();
            inertiaConstraint?.Dispose();
            colliderCollisionConstraint?.Dispose();
            motionConstraint?.Dispose();
            selfCollisionConstraint?.Dispose();
            distanceConstraint = null;
            bendingConstraint = null;
            tetherConstraint = null;
            angleConstraint = null;
            inertiaConstraint = null;
            colliderCollisionConstraint = null;
            motionConstraint = null;
            selfCollisionConstraint = null;
        }

        public void EnterdEditMode()
        {
            Dispose();
        }

        public void Initialize()
        {
            Dispose();

            const int capacity = 0;
            teamIdArray = new ExNativeArray<short>(capacity);
            nextPosArray = new ExNativeArray<float3>(capacity);
            oldPosArray = new ExNativeArray<float3>(capacity);
            oldRotArray = new ExNativeArray<quaternion>(capacity);
            basePosArray = new ExNativeArray<float3>(capacity);
            baseRotArray = new ExNativeArray<quaternion>(capacity);
            oldPositionArray = new ExNativeArray<float3>(capacity);
            oldRotationArray = new ExNativeArray<quaternion>(capacity);
            velocityPosArray = new ExNativeArray<float3>(capacity);
            dispPosArray = new ExNativeArray<float3>(capacity);
            velocityArray = new ExNativeArray<float3>(capacity);
            realVelocityArray = new ExNativeArray<float3>(capacity);
            frictionArray = new ExNativeArray<float>(capacity);
            staticFrictionArray = new ExNativeArray<float>(capacity);
            collisionNormalArray = new ExNativeArray<float3>(capacity);

            distanceConstraint = new DistanceConstraint();
            bendingConstraint = new TriangleBendingConstraint();
            tetherConstraint = new TetherConstraint();
            angleConstraint = new AngleConstraint();
            inertiaConstraint = new InertiaConstraint();
            colliderCollisionConstraint = new ColliderCollisionConstraint();
            motionConstraint = new MotionConstraint();
            selfCollisionConstraint = new SelfCollisionConstraint();

            SimulationStepCount = 0;

            isValid = true;

            Develop.DebugLog($"JobWorkerCount:{Unity.Jobs.LowLevel.Unsafe.JobsUtility.JobWorkerCount}");
        }

        public bool IsValid()
        {
            return isValid;
        }

        internal void RegisterProxyMesh(ClothProcess cprocess)
        {
            if (isValid == false)
                return;

            int teamId = cprocess.TeamId;
            var proxyMesh = cprocess.ProxyMeshContainer.shareVirtualMesh;
            ref var tdata = ref MagicaManager.Team.GetTeamDataRef(teamId);

            int pcnt = proxyMesh.VertexCount;
            tdata.particleChunk = teamIdArray.AddRange(pcnt, (short)teamId);
            nextPosArray.AddRange(pcnt);
            oldPosArray.AddRange(pcnt);
            oldRotArray.AddRange(pcnt);
            basePosArray.AddRange(pcnt);
            baseRotArray.AddRange(pcnt);
            oldPositionArray.AddRange(pcnt);
            oldRotationArray.AddRange(pcnt);
            velocityPosArray.AddRange(pcnt);
            dispPosArray.AddRange(pcnt);
            velocityArray.AddRange(pcnt);
            realVelocityArray.AddRange(pcnt);
            frictionArray.AddRange(pcnt);
            staticFrictionArray.AddRange(pcnt);
            collisionNormalArray.AddRange(pcnt);
        }

        internal void RegisterConstraint(ClothProcess cprocess)
        {
            if (isValid == false)
                return;

            int teamId = cprocess.TeamId;

            MagicaManager.Team.centerDataArray[teamId] = cprocess.inertiaConstraintData.centerData;

            distanceConstraint.Register(cprocess);
            bendingConstraint.Register(cprocess);
            inertiaConstraint.Register(cprocess);
            selfCollisionConstraint.Register(cprocess);
        }


        internal void ExitProxyMesh(ClothProcess cprocess)
        {
            if (isValid == false)
                return;

            int teamId = cprocess.TeamId;
            ref var tdata = ref MagicaManager.Team.GetTeamDataRef(teamId);
            tdata.flag.SetBits(TeamManager.Flag_Exit, true);

            var c = tdata.particleChunk;
            teamIdArray.RemoveAndFill(c);
            nextPosArray.Remove(c);
            oldPosArray.Remove(c);
            oldRotArray.Remove(c);
            basePosArray.Remove(c);
            baseRotArray.Remove(c);
            oldPositionArray.Remove(c);
            oldRotationArray.Remove(c);
            velocityPosArray.Remove(c);
            dispPosArray.Remove(c);
            velocityArray.Remove(c);
            realVelocityArray.Remove(c);
            frictionArray.Remove(c);
            staticFrictionArray.Remove(c);
            collisionNormalArray.Remove(c);

            tdata.particleChunk.Clear();

            distanceConstraint.Exit(cprocess);
            bendingConstraint.Exit(cprocess);
            inertiaConstraint.Exit(cprocess);
            selfCollisionConstraint.Exit(cprocess);
        }

        internal void WorkBufferUpdate()
        {
            int pcnt = ParticleCount;

            stepBasicPositionBuffer.MC2Resize(pcnt);
            stepBasicRotationBuffer.MC2Resize(pcnt);

            tempVectorBufferA.MC2Resize(pcnt);
            tempVectorBufferB.MC2Resize(pcnt);
            tempCountBuffer.MC2Resize(pcnt);
            tempFloatBufferA.MC2Resize(pcnt);
            tempRotationBufferA.MC2Resize(pcnt);
            tempRotationBufferB.MC2Resize(pcnt);

            selfCollisionConstraint.WorkBufferUpdate();
        }

        internal JobHandle ClothSimulationSchedule(JobHandle jobHandle)
        {
            var tm = MagicaManager.Team;
            var bm = MagicaManager.Bone;
            var vm = MagicaManager.VMesh;
            var wm = MagicaManager.Wind;
            var cm = MagicaManager.Collider;
            var tim = MagicaManager.Time;

            int normalClothTeamCount = tm.batchNormalClothTeamList.Length;
            int splitClothTeamCount = tm.batchSplitClothTeamList.Length;
            bool useNormalClothJob = normalClothTeamCount > 0;
            bool useSplitClothJob = splitClothTeamCount > 0;

            if (useNormalClothJob == false && useSplitClothJob == false)
                return jobHandle;

            int maxUpdateCount = tm.TeamMaxUpdateCount;

            int workerCount = math.max(WorkerCount, 1);
            workerCount *= 5;

            JobHandle normalClothJobHandle = new JobHandle();
            JobHandle splitClothJobHandle = new JobHandle();
            JobHandle selfIntersectJobHandle = new JobHandle();
            JobHandle solverIntersectJobHandle = new JobHandle();

            if (useSplitClothJob)
            {
                selfCollisionConstraint.contactQueue.Clear();
                selfCollisionConstraint.contactList.Clear();
                selfCollisionConstraint.intersectQueue.Clear();
                selfCollisionConstraint.intersectList.Clear();

                bool useEdgeCollision = tm.teamStatus.Value.z > 0;
                bool useSelfCollision = tm.teamStatus.Value.w > 0;

                bool useIntersect = selfCollisionConstraint.IntersectCount > 0;

                var splitPre_A_Job = new SplitPre_A_Job()
                {
                    workerCount = workerCount,

                    batchSelfTeamList = tm.batchSplitClothTeamList,
                    teamDataArray = tm.teamDataArray.GetNativeArray(),

                    transformLocalToWorldMatrixArray = bm.localToWorldMatrixArray.GetNativeArray(),

                    attributes = vm.attributes.GetNativeArray(),
                    localPositions = vm.localPositions.GetNativeArray(),
                    localNormals = vm.localNormals.GetNativeArray(),
                    localTangents = vm.localTangents.GetNativeArray(),
                    boneWeights = vm.boneWeights.GetNativeArray(),
                    skinBoneTransformIndices = vm.skinBoneTransformIndices.GetNativeArray(),
                    skinBoneBindPoses = vm.skinBoneBindPoses.GetNativeArray(),
                    positions = vm.positions.GetNativeArray(),
                    rotations = vm.rotations.GetNativeArray(),
                };
                splitClothJobHandle = splitPre_A_Job.Schedule(splitClothTeamCount * workerCount, 1, jobHandle);

                var splitPre_B_Job = new SplitPre_B_Job()
                {
                    simulationDeltaTime = MagicaManager.Time.SimulationDeltaTime,

                    batchSelfTeamList = tm.batchSplitClothTeamList,
                    teamDataArray = tm.teamDataArray.GetNativeArray(),
                    centerDataArray = tm.centerDataArray.GetNativeArray(),
                    teamWindArray = tm.teamWindArray.GetNativeArray(),
                    parameterArray = tm.parameterArray.GetNativeArray(),

                    windZoneCount = wm.WindCount,
                    windDataArray = wm.windDataArray.GetNativeArray(),

                    transformPositionArray = bm.positionArray.GetNativeArray(),
                    transformRotationArray = bm.rotationArray.GetNativeArray(),
                    transformScaleArray = bm.scaleArray.GetNativeArray(),

                    positions = vm.positions.GetNativeArray(),
                    rotations = vm.rotations.GetNativeArray(),
                    vertexBindPoseRotations = vm.vertexBindPoseRotations.GetNativeArray(),

                    fixedArray = inertiaConstraint.fixedArray.GetNativeArray(),
                };
                splitClothJobHandle = splitPre_B_Job.Schedule(splitClothTeamCount, 1, splitClothJobHandle);

                var splitPre_C_Job = new SplitPre_C_Job()
                {
                    workerCount = workerCount,

                    batchSelfTeamList = tm.batchSplitClothTeamList,
                    teamDataArray = tm.teamDataArray.GetNativeArray(),
                    centerDataArray = tm.centerDataArray.GetNativeArray(),
                    parameterArray = tm.parameterArray.GetNativeArray(),

                    transformPositionArray = bm.positionArray.GetNativeArray(),
                    transformRotationArray = bm.rotationArray.GetNativeArray(),
                    transformScaleArray = bm.scaleArray.GetNativeArray(),
                    transformLocalPositionArray = bm.localPositionArray.GetNativeArray(),
                    transformLocalRotationArray = bm.localRotationArray.GetNativeArray(),
                    transformLocalScaleArray = bm.localScaleArray.GetNativeArray(),

                    positions = vm.positions.GetNativeArray(),
                    rotations = vm.rotations.GetNativeArray(),
                    vertexDepths = vm.vertexDepths.GetNativeArray(),

                    nextPosArray = nextPosArray.GetNativeArray(),
                    oldPosArray = oldPosArray.GetNativeArray(),
                    oldRotArray = oldRotArray.GetNativeArray(),
                    basePosArray = basePosArray.GetNativeArray(),
                    baseRotArray = baseRotArray.GetNativeArray(),
                    oldPositionArray = oldPositionArray.GetNativeArray(),
                    oldRotationArray = oldRotationArray.GetNativeArray(),
                    velocityPosArray = velocityPosArray.GetNativeArray(),
                    dispPosArray = dispPosArray.GetNativeArray(),
                    velocityArray = velocityArray.GetNativeArray(),
                    realVelocityArray = realVelocityArray.GetNativeArray(),
                    frictionArray = frictionArray.GetNativeArray(),
                    staticFrictionArray = staticFrictionArray.GetNativeArray(),
                    collisionNormalArray = collisionNormalArray.GetNativeArray(),

                    colliderFlagArray = cm.flagArray.GetNativeArray(),
                    colliderCenterArray = cm.centerArray.GetNativeArray(),
                    colliderFramePositions = cm.framePositions.GetNativeArray(),
                    colliderFrameRotations = cm.frameRotations.GetNativeArray(),
                    colliderFrameScales = cm.frameScales.GetNativeArray(),
                    colliderOldFramePositions = cm.oldFramePositions.GetNativeArray(),
                    colliderOldFrameRotations = cm.oldFrameRotations.GetNativeArray(),
                    colliderNowPositions = cm.nowPositions.GetNativeArray(),
                    colliderNowRotations = cm.nowRotations.GetNativeArray(),
                    colliderOldPositions = cm.oldPositions.GetNativeArray(),
                    colliderOldRotations = cm.oldRotations.GetNativeArray(),
                    colliderMainColliderIndices = cm.mainColliderIndices.GetNativeArray(),
                };
                splitClothJobHandle = splitPre_C_Job.Schedule(splitClothTeamCount * workerCount, 1, splitClothJobHandle);

                bool useIntersectJob = false;
                if (useSelfCollision && maxUpdateCount > 0 && useIntersect)
                {
                    var selfDetectionIntersect_job = new SelfCollisionConstraint.SelfDetectionIntersectJob()
                    {
                        workerCount = workerCount,
                        frameIndex = Time.frameCount % Define.System.SelfCollisionIntersectDiv,
                        batchSelfTeamList = tm.batchSplitClothTeamList,
                        teamDataArray = tm.teamDataArray.GetNativeArray(),
                        primitiveArrayB = selfCollisionConstraint.primitiveArrayB.GetNativeArray(),
                        uniformGridStartCountBuffer = selfCollisionConstraint.uniformGridStartCountBuffer.GetNativeArray(),
                        intersectQueue = selfCollisionConstraint.intersectQueue.AsParallelWriter(),
                    };
                    selfIntersectJobHandle = selfDetectionIntersect_job.Schedule(splitClothTeamCount * workerCount, 1, jobHandle);

                    var selfConvertIntersectList_job = new SelfCollisionConstraint.SelfConvertIntersectListJob()
                    {
                        intersectQueue = selfCollisionConstraint.intersectQueue,
                        intersectList = selfCollisionConstraint.intersectList,
                    };
                    selfIntersectJobHandle = selfConvertIntersectList_job.Schedule(selfIntersectJobHandle);
                    useIntersectJob = true;
                }

                for (int updateIndex = 0; updateIndex < maxUpdateCount; updateIndex++)
                {
                    bool isFirstStep = updateIndex == 0;

                    var splitStep_A_job = new SplitStep_A_Job()
                    {
                        updateIndex = updateIndex,
                        simulationPower = tim.SimulationPower,
                        simulationDeltaTime = tim.SimulationDeltaTime,
                        batchSelfTeamList = tm.batchSplitClothTeamList,
                        teamDataArray = tm.teamDataArray.GetNativeArray(),
                        centerDataArray = tm.centerDataArray.GetNativeArray(),
                        teamWindArray = tm.teamWindArray.GetNativeArray(),
                        parameterArray = tm.parameterArray.GetNativeArray(),
                        colliderFlagArray = cm.flagArray.GetNativeArray(),
                        colliderSizeArray = cm.sizeArray.GetNativeArray(),
                        colliderFramePositions = cm.framePositions.GetNativeArray(),
                        colliderFrameRotations = cm.frameRotations.GetNativeArray(),
                        colliderFrameScales = cm.frameScales.GetNativeArray(),
                        colliderOldFramePositions = cm.oldFramePositions.GetNativeArray(),
                        colliderOldFrameRotations = cm.oldFrameRotations.GetNativeArray(),
                        colliderNowPositions = cm.nowPositions.GetNativeArray(),
                        colliderNowRotations = cm.nowRotations.GetNativeArray(),
                        colliderOldPositions = cm.oldPositions.GetNativeArray(),
                        colliderOldRotations = cm.oldRotations.GetNativeArray(),
                        colliderWorkDataArray = cm.workDataArray.GetNativeArray(),
                    };
                    splitClothJobHandle = splitStep_A_job.Schedule(splitClothTeamCount, 1, splitClothJobHandle);

                    var splitStep_B_job = new SplitStep_B_Job()
                    {
                        workerCount = workerCount,
                        updateIndex = updateIndex,
                        simulationPower = tim.SimulationPower,
                        simulationDeltaTime = tim.SimulationDeltaTime,
                        batchSelfTeamList = tm.batchSplitClothTeamList,
                        teamDataArray = tm.teamDataArray.GetNativeArray(),
                        centerDataArray = tm.centerDataArray.GetNativeArray(),
                        teamWindArray = tm.teamWindArray.GetNativeArray(),
                        parameterArray = tm.parameterArray.GetNativeArray(),
                        windZoneCount = wm.WindCount,
                        windDataArray = wm.windDataArray.GetNativeArray(),
                        attributes = vm.attributes.GetNativeArray(),
                        depthArray = vm.vertexDepths.GetNativeArray(),
                        positions = vm.positions.GetNativeArray(),
                        rotations = vm.rotations.GetNativeArray(),
                        vertexRootIndices = vm.vertexRootIndices.GetNativeArray(),
                        nextPosArray = nextPosArray.GetNativeArray(),
                        oldPosArray = oldPosArray.GetNativeArray(),
                        basePosArray = basePosArray.GetNativeArray(),
                        baseRotArray = baseRotArray.GetNativeArray(),
                        oldPositionArray = oldPositionArray.GetNativeArray(),
                        oldRotationArray = oldRotationArray.GetNativeArray(),
                        velocityPosArray = velocityPosArray.GetNativeArray(),
                        velocityArray = velocityArray.GetNativeArray(),
                        frictionArray = frictionArray.GetNativeArray(),
                        stepBasicPositionBuffer = stepBasicPositionBuffer,
                        stepBasicRotationBuffer = stepBasicRotationBuffer,
                    };
                    splitClothJobHandle = splitStep_B_job.Schedule(splitClothTeamCount * workerCount, 1, splitClothJobHandle);

                    var splitStep_C_job = new SplitStep_C_Job()
                    {
                        workerCount = workerCount,
                        updateIndex = updateIndex,
                        batchSelfTeamList = tm.batchSplitClothTeamList,
                        teamDataArray = tm.teamDataArray.GetNativeArray(),
                        attributes = vm.attributes.GetNativeArray(),
                        vertexRootIndices = vm.vertexRootIndices.GetNativeArray(),
                        vertexParentIndices = vm.vertexParentIndices.GetNativeArray(),
                        baseLineStartDataIndices = vm.baseLineStartDataIndices.GetNativeArray(),
                        baseLineDataCounts = vm.baseLineDataCounts.GetNativeArray(),
                        baseLineData = vm.baseLineData.GetNativeArray(),
                        vertexLocalPositions = vm.vertexLocalPositions.GetNativeArray(),
                        vertexLocalRotations = vm.vertexLocalRotations.GetNativeArray(),
                        basePosArray = basePosArray.GetNativeArray(),
                        baseRotArray = baseRotArray.GetNativeArray(),
                        stepBasicPositionBuffer = stepBasicPositionBuffer,
                        stepBasicRotationBuffer = stepBasicRotationBuffer,
                    };
                    splitClothJobHandle = splitStep_C_job.Schedule(splitClothTeamCount * workerCount, 1, splitClothJobHandle);

                    var splitStep_D_job = new SplitStep_D_Job()
                    {
                        workerCount = workerCount,
                        updateIndex = updateIndex,
                        simulationPower = tim.SimulationPower,
                        batchSelfTeamList = tm.batchSplitClothTeamList,
                        teamDataArray = tm.teamDataArray.GetNativeArray(),
                        centerDataArray = tm.centerDataArray.GetNativeArray(),
                        parameterArray = tm.parameterArray.GetNativeArray(),
                        attributes = vm.attributes.GetNativeArray(),
                        depthArray = vm.vertexDepths.GetNativeArray(),
                        vertexRootIndices = vm.vertexRootIndices.GetNativeArray(),
                        nextPosArray = nextPosArray.GetNativeArray(),
                        basePosArray = basePosArray.GetNativeArray(),
                        velocityPosArray = velocityPosArray.GetNativeArray(),
                        frictionArray = frictionArray.GetNativeArray(),
                        distanceIndexArray = distanceConstraint.indexArray.GetNativeArray(),
                        distanceDataArray = distanceConstraint.dataArray.GetNativeArray(),
                        distanceDistanceArray = distanceConstraint.distanceArray.GetNativeArray(),
                        stepBasicPositionBuffer = stepBasicPositionBuffer,
                    };
                    splitClothJobHandle = splitStep_D_job.Schedule(splitClothTeamCount * workerCount, 1, splitClothJobHandle);

                    var splitStep_Angle_job = new SplitStep_Angle_Job()
                    {
                        workerCount = workerCount,
                        updateIndex = updateIndex,
                        simulationPower = tim.SimulationPower,
                        batchSelfTeamList = tm.batchSplitClothTeamList,
                        teamDataArray = tm.teamDataArray.GetNativeArray(),
                        parameterArray = tm.parameterArray.GetNativeArray(),
                        attributes = vm.attributes.GetNativeArray(),
                        depthArray = vm.vertexDepths.GetNativeArray(),
                        vertexRootIndices = vm.vertexRootIndices.GetNativeArray(),
                        vertexParentIndices = vm.vertexParentIndices.GetNativeArray(),
                        baseLineStartDataIndices = vm.baseLineStartDataIndices.GetNativeArray(),
                        baseLineDataCounts = vm.baseLineDataCounts.GetNativeArray(),
                        baseLineData = vm.baseLineData.GetNativeArray(),
                        nextPosArray = nextPosArray.GetNativeArray(),
                        velocityPosArray = velocityPosArray.GetNativeArray(),
                        frictionArray = frictionArray.GetNativeArray(),
                        distanceIndexArray = distanceConstraint.indexArray.GetNativeArray(),
                        distanceDataArray = distanceConstraint.dataArray.GetNativeArray(),
                        distanceDistanceArray = distanceConstraint.distanceArray.GetNativeArray(),
                        stepBasicPositionBuffer = stepBasicPositionBuffer,
                        stepBasicRotationBuffer = stepBasicRotationBuffer,
                        tempVectorBufferA = tempVectorBufferA,
                        tempVectorBufferB = tempVectorBufferB,
                        tempFloatBufferA = tempFloatBufferA,
                        tempRotationBufferA = tempRotationBufferA,
                        tempRotationBufferB = tempRotationBufferB,
                    };
                    splitClothJobHandle = splitStep_Angle_job.Schedule(splitClothTeamCount * workerCount, 1, splitClothJobHandle);

                    var splitStep_Triangle_job = new SplitStep_Triangle_Job()
                    {
                        workerCount = workerCount,
                        updateIndex = updateIndex,
                        simulationPower = tim.SimulationPower,
                        batchSelfTeamList = tm.batchSplitClothTeamList,
                        teamDataArray = tm.teamDataArray.GetNativeArray(),
                        parameterArray = tm.parameterArray.GetNativeArray(),
                        attributes = vm.attributes.GetNativeArray(),
                        depthArray = vm.vertexDepths.GetNativeArray(),
                        nextPosArray = nextPosArray.GetNativeArray(),
                        frictionArray = frictionArray.GetNativeArray(),
                        bendingTrianglePairArray = bendingConstraint.trianglePairArray.GetNativeArray(),
                        bendingRestAngleOrVolumeArray = bendingConstraint.restAngleOrVolumeArray.GetNativeArray(),
                        bendingSignOrVolumeArray = bendingConstraint.signOrVolumeArray.GetNativeArray(),
                        tempVectorBufferA = tempVectorBufferA,
                        tempCountBuffer = tempCountBuffer,
                    };
                    splitClothJobHandle = splitStep_Triangle_job.Schedule(splitClothTeamCount * workerCount, 1, splitClothJobHandle);

                    var splitStep_E_job = new SplitStep_E_Job()
                    {
                        workerCount = workerCount,
                        updateIndex = updateIndex,
                        simulationPower = tim.SimulationPower,
                        batchSelfTeamList = tm.batchSplitClothTeamList,
                        teamDataArray = tm.teamDataArray.GetNativeArray(),
                        parameterArray = tm.parameterArray.GetNativeArray(),
                        attributes = vm.attributes.GetNativeArray(),
                        depthArray = vm.vertexDepths.GetNativeArray(),
                        nextPosArray = nextPosArray.GetNativeArray(),
                        basePosArray = basePosArray.GetNativeArray(),
                        velocityPosArray = velocityPosArray.GetNativeArray(),
                        frictionArray = frictionArray.GetNativeArray(),
                        collisionNormalArray = collisionNormalArray.GetNativeArray(),
                        colliderFlagArray = cm.flagArray.GetNativeArray(),
                        colliderWorkDataArray = cm.workDataArray.GetNativeArray(),
                        tempVectorBufferA = tempVectorBufferA,
                        tempCountBuffer = tempCountBuffer,
                    };
                    splitClothJobHandle = splitStep_E_job.Schedule(splitClothTeamCount * workerCount, 1, splitClothJobHandle);

                    if (useEdgeCollision)
                    {
                        var splitStep_Edge_job = new SplitStep_Edge_Job()
                        {
                            workerCount = workerCount,
                            updateIndex = updateIndex,
                            simulationPower = tim.SimulationPower,
                            batchSelfTeamList = tm.batchSplitClothTeamList,
                            teamDataArray = tm.teamDataArray.GetNativeArray(),
                            parameterArray = tm.parameterArray.GetNativeArray(),
                            attributes = vm.attributes.GetNativeArray(),
                            depthArray = vm.vertexDepths.GetNativeArray(),
                            edges = vm.edges.GetNativeArray(),
                            nextPosArray = nextPosArray.GetNativeArray(),
                            colliderFlagArray = cm.flagArray.GetNativeArray(),
                            colliderWorkDataArray = cm.workDataArray.GetNativeArray(),
                            tempVectorBufferA = tempVectorBufferA,
                            tempVectorBufferB = tempVectorBufferB,
                            tempCountBuffer = tempCountBuffer,
                            tempFloatBufferA = tempFloatBufferA,
                        };
                        splitClothJobHandle = splitStep_Edge_job.Schedule(splitClothTeamCount * workerCount, 1, splitClothJobHandle);
                    }

                    if (useSelfCollision)
                    {
                        var splitStep_F_Self_job = new SplitStep_F_Self_Job()
                        {
                            workerCount = workerCount,
                            updateIndex = updateIndex,
                            simulationPower = tim.SimulationPower,
                            batchSelfTeamList = tm.batchSplitClothTeamList,
                            teamDataArray = tm.teamDataArray.GetNativeArray(),
                            parameterArray = tm.parameterArray.GetNativeArray(),
                            attributes = vm.attributes.GetNativeArray(),
                            depthArray = vm.vertexDepths.GetNativeArray(),
                            nextPosArray = nextPosArray.GetNativeArray(),
                            basePosArray = basePosArray.GetNativeArray(),
                            baseRotArray = baseRotArray.GetNativeArray(),
                            velocityPosArray = velocityPosArray.GetNativeArray(),
                            frictionArray = frictionArray.GetNativeArray(),
                            collisionNormalArray = collisionNormalArray.GetNativeArray(),
                            distanceIndexArray = distanceConstraint.indexArray.GetNativeArray(),
                            distanceDataArray = distanceConstraint.dataArray.GetNativeArray(),
                            distanceDistanceArray = distanceConstraint.distanceArray.GetNativeArray(),
                            tempVectorBufferA = tempVectorBufferA,
                            tempVectorBufferB = tempVectorBufferB,
                            tempCountBuffer = tempCountBuffer,
                            tempFloatBufferA = tempFloatBufferA,
                        };
                        splitClothJobHandle = splitStep_F_Self_job.Schedule(splitClothTeamCount * workerCount, 1, splitClothJobHandle);

                        if (isFirstStep && useIntersectJob)
                        {
                            splitClothJobHandle = JobHandle.CombineDependencies(selfIntersectJobHandle, splitClothJobHandle);
                        }

                        if (isFirstStep)
                        {
                            var selfStep_UpdatePrimitive_job = new SelfCollisionConstraint.SelfStep_UpdatePrimitiveJob()
                            {
                                workerCount = 3,
                                updateIndex = updateIndex,
                                simulationPower = tim.SimulationPower,
                                batchSelfTeamList = tm.batchSplitClothTeamList,
                                teamDataArray = tm.teamDataArray.GetNativeArray(),
                                parameterArray = tm.parameterArray.GetNativeArray(),
                                nextPosArray = nextPosArray.GetNativeArray(),
                                oldPosArray = oldPosArray.GetNativeArray(),
                                frictionArray = frictionArray.GetNativeArray(),
                                useIntersect = useIntersect,
                                primitiveArrayB = selfCollisionConstraint.primitiveArrayB.GetNativeArray(),
                                intersectFlagArray = selfCollisionConstraint.intersectFlagArray,
                            };
                            splitClothJobHandle = selfStep_UpdatePrimitive_job.Schedule(splitClothTeamCount * 3, 1, splitClothJobHandle);

                            var selfStep_UpdateGrid_job = new SelfCollisionConstraint.SelfStep_UpdateGridJob()
                            {
                                kindCount = 3,
                                updateIndex = updateIndex,
                                simulationPower = tim.SimulationPower,
                                batchSelfTeamList = tm.batchSplitClothTeamList,
                                teamDataArray = tm.teamDataArray.GetNativeArray(),
                                primitiveArrayB = selfCollisionConstraint.primitiveArrayB.GetNativeArray(),
                                uniformGridStartCountBuffer = selfCollisionConstraint.uniformGridStartCountBuffer.GetNativeArray(),
                            };
                            splitClothJobHandle = selfStep_UpdateGrid_job.Schedule(splitClothTeamCount * 3, 1, splitClothJobHandle);

                            var selfStep_DetectionContact_job = new SelfCollisionConstraint.SelfStep_DetectionContactJob()
                            {
                                updateIndex = updateIndex,
                                workerCount = workerCount,
                                teamCount = splitClothTeamCount,
                                batchSelfTeamList = tm.batchSplitClothTeamList,
                                teamDataArray = tm.teamDataArray.GetNativeArray(),
                                nextPosArray = nextPosArray.GetNativeArray(),
                                oldPosArray = oldPosArray.GetNativeArray(),
                                primitiveArrayB = selfCollisionConstraint.primitiveArrayB.GetNativeArray(),
                                uniformGridStartCountBuffer = selfCollisionConstraint.uniformGridStartCountBuffer.GetNativeArray(),
                                contactQueue = selfCollisionConstraint.contactQueue.AsParallelWriter(),
                            };
                            splitClothJobHandle = selfStep_DetectionContact_job.Schedule(splitClothTeamCount * 6 * workerCount, 1, splitClothJobHandle);

                            var selfStep_ConvertContactList_job = new SelfCollisionConstraint.SelfStep_ConvertContactListJob()
                            {
                                contactQueue = selfCollisionConstraint.contactQueue,
                                contactList = selfCollisionConstraint.contactList,
                            };
                            splitClothJobHandle = selfStep_ConvertContactList_job.Schedule(splitClothJobHandle);
                        }
                        else
                        {
                            var selfStep_UpdateContact_job = new SelfCollisionConstraint.SelfStep_UpdateContactJob()
                            {
                                first = updateIndex == 0,
                                contactList = selfCollisionConstraint.contactList,
                                nextPosArray = nextPosArray.GetNativeArray(),
                                oldPosArray = oldPosArray.GetNativeArray(),
                                primitiveArrayB = selfCollisionConstraint.primitiveArrayB.GetNativeArray(),
                            };
                            splitClothJobHandle = selfStep_UpdateContact_job.Schedule(selfCollisionConstraint.contactList, 256, splitClothJobHandle);
                        }

                        for (int i = 0; i < Define.System.SelfCollisionSolverIteration; i++)
                        {
                            var selfStep_SolverContact_job = new SelfCollisionConstraint.SelfStep_SolverContactJob()
                            {
                                nextPosArray = nextPosArray.GetNativeArray(),
                                primitiveArrayB = selfCollisionConstraint.primitiveArrayB.GetNativeArray(),
                                contactList = selfCollisionConstraint.contactList,
                                tempVectorBufferA = tempVectorBufferA,
                                tempCountBuffer = tempCountBuffer,
                            };
                            splitClothJobHandle = selfStep_SolverContact_job.Schedule(selfCollisionConstraint.contactList, 128, splitClothJobHandle);

                            var selfStep_SumContact_job = new SelfCollisionConstraint.SelfStep_SumContactJob()
                            {
                                updateIndex = updateIndex,
                                batchSelfTeamList = tm.batchSplitClothTeamList,
                                teamDataArray = tm.teamDataArray.GetNativeArray(),
                                nextPosArray = nextPosArray.GetNativeArray(),
                                tempVectorBufferA = tempVectorBufferA,
                                tempCountBuffer = tempCountBuffer,
                            };
                            splitClothJobHandle = selfStep_SumContact_job.Schedule(splitClothTeamCount, 1, splitClothJobHandle);
                        }

                        var splitStep_G_Self_job = new SplitStep_G_Self_Job()
                        {
                            workerCount = workerCount,
                            updateIndex = updateIndex,
                            simulationDeltaTime = tim.SimulationDeltaTime,
                            batchSelfTeamList = tm.batchSplitClothTeamList,
                            teamDataArray = tm.teamDataArray.GetNativeArray(),
                            centerDataArray = tm.centerDataArray.GetNativeArray(),
                            parameterArray = tm.parameterArray.GetNativeArray(),
                            attributes = vm.attributes.GetNativeArray(),
                            depthArray = vm.vertexDepths.GetNativeArray(),
                            nextPosArray = nextPosArray.GetNativeArray(),
                            oldPosArray = oldPosArray.GetNativeArray(),
                            velocityPosArray = velocityPosArray.GetNativeArray(),
                            velocityArray = velocityArray.GetNativeArray(),
                            realVelocityArray = realVelocityArray.GetNativeArray(),
                            frictionArray = frictionArray.GetNativeArray(),
                            staticFrictionArray = staticFrictionArray.GetNativeArray(),
                            collisionNormalArray = collisionNormalArray.GetNativeArray(),
                            colliderNowPositions = cm.nowPositions.GetNativeArray(),
                            colliderNowRotations = cm.nowRotations.GetNativeArray(),
                            colliderOldPositions = cm.oldPositions.GetNativeArray(),
                            colliderOldRotations = cm.oldRotations.GetNativeArray(),
                        };
                        splitClothJobHandle = splitStep_G_Self_job.Schedule(splitClothTeamCount * workerCount, 1, splitClothJobHandle);
                    }
                    else
                    {
                        var splitStep_FG_NoSelf_job = new SplitStep_FG_NoSelf_Job()
                        {
                            workerCount = workerCount,
                            updateIndex = updateIndex,
                            simulationPower = tim.SimulationPower,
                            simulationDeltaTime = tim.SimulationDeltaTime,
                            batchSelfTeamList = tm.batchSplitClothTeamList,
                            teamDataArray = tm.teamDataArray.GetNativeArray(),
                            centerDataArray = tm.centerDataArray.GetNativeArray(),
                            parameterArray = tm.parameterArray.GetNativeArray(),
                            attributes = vm.attributes.GetNativeArray(),
                            depthArray = vm.vertexDepths.GetNativeArray(),
                            nextPosArray = nextPosArray.GetNativeArray(),
                            oldPosArray = oldPosArray.GetNativeArray(),
                            basePosArray = basePosArray.GetNativeArray(),
                            baseRotArray = baseRotArray.GetNativeArray(),
                            velocityPosArray = velocityPosArray.GetNativeArray(),
                            velocityArray = velocityArray.GetNativeArray(),
                            realVelocityArray = realVelocityArray.GetNativeArray(),
                            frictionArray = frictionArray.GetNativeArray(),
                            staticFrictionArray = staticFrictionArray.GetNativeArray(),
                            collisionNormalArray = collisionNormalArray.GetNativeArray(),
                            colliderNowPositions = cm.nowPositions.GetNativeArray(),
                            colliderNowRotations = cm.nowRotations.GetNativeArray(),
                            colliderOldPositions = cm.oldPositions.GetNativeArray(),
                            colliderOldRotations = cm.oldRotations.GetNativeArray(),
                            distanceIndexArray = distanceConstraint.indexArray.GetNativeArray(),
                            distanceDataArray = distanceConstraint.dataArray.GetNativeArray(),
                            distanceDistanceArray = distanceConstraint.distanceArray.GetNativeArray(),
                            tempVectorBufferA = tempVectorBufferA,
                            tempVectorBufferB = tempVectorBufferB,
                            tempCountBuffer = tempCountBuffer,
                            tempFloatBufferA = tempFloatBufferA,
                        };
                        splitClothJobHandle = splitStep_FG_NoSelf_job.Schedule(splitClothTeamCount * workerCount, 1, splitClothJobHandle);
                    }
                }

                var splitPost_DisplayPos_job = new SplitPost_DisplayPos_Job()
                {
                    workerCount = workerCount,
                    simulationDeltaTime = MagicaManager.Time.SimulationDeltaTime,

                    batchSelfTeamList = tm.batchSplitClothTeamList,
                    teamDataArray = tm.teamDataArray.GetNativeArray(),

                    attributes = vm.attributes.GetNativeArray(),
                    positions = vm.positions.GetNativeArray(),
                    rotations = vm.rotations.GetNativeArray(),
                    vertexRootIndices = vm.vertexRootIndices.GetNativeArray(),

                    oldPosArray = oldPosArray.GetNativeArray(),
                    oldPositionArray = oldPositionArray.GetNativeArray(),
                    oldRotationArray = oldRotationArray.GetNativeArray(),
                    dispPosArray = dispPosArray.GetNativeArray(),
                    realVelocityArray = realVelocityArray.GetNativeArray(),
                };
                splitClothJobHandle = splitPost_DisplayPos_job.Schedule(splitClothTeamCount * workerCount, 1, splitClothJobHandle);

                if (useIntersectJob)
                {
                    var self_ClearIntersect_job = new SelfCollisionConstraint.SelfClearIntersectJob()
                    {
                        batchSelfTeamList = tm.batchSplitClothTeamList,
                        teamDataArray = tm.teamDataArray.GetNativeArray(),
                        intersectFlagArray = selfCollisionConstraint.intersectFlagArray,
                    };
                    solverIntersectJobHandle = self_ClearIntersect_job.Schedule(splitClothTeamCount, 1, splitClothJobHandle);

                    var self_SolverIntersect_job = new SelfCollisionConstraint.SelfSolverIntersectJob()
                    {
                        nextPosArray = nextPosArray.GetNativeArray(),
                        intersectList = selfCollisionConstraint.intersectList,
                        intersectFlagArray = selfCollisionConstraint.intersectFlagArray,
                    };
                    solverIntersectJobHandle = self_SolverIntersect_job.Schedule(selfCollisionConstraint.intersectList, 128, solverIntersectJobHandle);
                }

                var splitPost_CalcProxy_job = new SplitPost_CalcProxy_Job()
                {
                    workerCount = workerCount,

                    batchSelfTeamList = tm.batchSplitClothTeamList,
                    teamDataArray = tm.teamDataArray.GetNativeArray(),
                    parameterArray = tm.parameterArray.GetNativeArray(),

                    attributes = vm.attributes.GetNativeArray(),
                    positions = vm.positions.GetNativeArray(),
                    rotations = vm.rotations.GetNativeArray(),
                    baseLineStartDataIndices = vm.baseLineStartDataIndices.GetNativeArray(),
                    baseLineDataCounts = vm.baseLineDataCounts.GetNativeArray(),
                    baseLineData = vm.baseLineData.GetNativeArray(),
                    vertexLocalPositions = vm.vertexLocalPositions.GetNativeArray(),
                    vertexLocalRotations = vm.vertexLocalRotations.GetNativeArray(),
                    vertexChildIndexArray = vm.vertexChildIndexArray.GetNativeArray(),
                    vertexChildDataArray = vm.vertexChildDataArray.GetNativeArray(),
                    baseLineFlags = vm.baseLineFlags.GetNativeArray(),
                };
                splitClothJobHandle = splitPost_CalcProxy_job.Schedule(splitClothTeamCount * workerCount, 1, splitClothJobHandle);

                var splitPost_CalcProxyTriangle_job = new SplitPost_CalcProxyTriangle_Job()
                {
                    workerCount = workerCount,

                    batchSelfTeamList = tm.batchSplitClothTeamList,
                    teamDataArray = tm.teamDataArray.GetNativeArray(),

                    positions = vm.positions.GetNativeArray(),
                    triangles = vm.triangles.GetNativeArray(),
                    triangleNormals = vm.triangleNormals.GetNativeArray(),
                    triangleTangents = vm.triangleTangents.GetNativeArray(),
                    uvs = vm.uv.GetNativeArray(),
                };
                splitClothJobHandle = splitPost_CalcProxyTriangle_job.Schedule(splitClothTeamCount * workerCount, 1, splitClothJobHandle);

                var splitPost_SumProxyTriangleAndTransform_job = new SplitPost_SumProxyTriangleAndTransform_Job()
                {
                    workerCount = workerCount,

                    batchSelfTeamList = tm.batchSplitClothTeamList,
                    teamDataArray = tm.teamDataArray.GetNativeArray(),

                    transformPositionArray = bm.positionArray.GetNativeArray(),
                    transformRotationArray = bm.rotationArray.GetNativeArray(),

                    positions = vm.positions.GetNativeArray(),
                    rotations = vm.rotations.GetNativeArray(),
                    triangleNormals = vm.triangleNormals.GetNativeArray(),
                    triangleTangents = vm.triangleTangents.GetNativeArray(),
                    vertexToTriangles = vm.vertexToTriangles.GetNativeArray(),
                    normalAdjustmentRotations = vm.normalAdjustmentRotations.GetNativeArray(),
                    vertexToTransformRotations = vm.vertexToTransformRotations.GetNativeArray(),
                };
                splitClothJobHandle = splitPost_SumProxyTriangleAndTransform_job.Schedule(splitClothTeamCount * workerCount, 1, splitClothJobHandle);

                var splitPost_TeamCollider_job = new SplitPost_TeamCollider_Job()
                {
                    simulationDeltaTime = MagicaManager.Time.SimulationDeltaTime,

                    batchSelfTeamList = tm.batchSplitClothTeamList,
                    teamDataArray = tm.teamDataArray.GetNativeArray(),
                    centerDataArray = tm.centerDataArray.GetNativeArray(),

                    colliderFramePositions = cm.framePositions.GetNativeArray(),
                    colliderFrameRotations = cm.frameRotations.GetNativeArray(),
                    colliderOldFramePositions = cm.oldFramePositions.GetNativeArray(),
                    colliderOldFrameRotations = cm.oldFrameRotations.GetNativeArray(),

                    transformPositionArray = bm.positionArray.GetNativeArray(),
                    transformRotationArray = bm.rotationArray.GetNativeArray(),
                    transformScaleArray = bm.scaleArray.GetNativeArray(),
                    transformLocalPositionArray = bm.localPositionArray.GetNativeArray(),
                    transformLocalRotationArray = bm.localRotationArray.GetNativeArray(),

                    attributes = vm.attributes.GetNativeArray(),
                    vertexParentIndices = vm.vertexParentIndices.GetNativeArray(),
                };
                splitClothJobHandle = splitPost_TeamCollider_job.Schedule(splitClothTeamCount, 1, splitClothJobHandle);

                if (useIntersectJob)
                {
                    splitClothJobHandle = JobHandle.CombineDependencies(splitClothJobHandle, solverIntersectJobHandle);
                }
            }

            if (useNormalClothJob)
            {
                var normalJob = new SimulationNormalJob()
                {
                    batchNormalTeamList = tm.batchNormalClothTeamList,
                    simulationPower = tim.SimulationPower,
                    simulationDeltaTime = tim.SimulationDeltaTime,
                    mappingCount = tm.MappingCount,

                    teamDataArray = tm.teamDataArray.GetNativeArray(),
                    centerDataArray = tm.centerDataArray.GetNativeArray(),
                    teamWindArray = tm.teamWindArray.GetNativeArray(),
                    parameterArray = tm.parameterArray.GetNativeArray(),

                    windZoneCount = wm.WindCount,
                    windDataArray = wm.windDataArray.GetNativeArray(),

                    transformPositionArray = bm.positionArray.GetNativeArray(),
                    transformRotationArray = bm.rotationArray.GetNativeArray(),
                    transformScaleArray = bm.scaleArray.GetNativeArray(),
                    transformLocalToWorldMatrixArray = bm.localToWorldMatrixArray.GetNativeArray(),
                    transformLocalPositionArray = bm.localPositionArray.GetNativeArray(),
                    transformLocalRotationArray = bm.localRotationArray.GetNativeArray(),
                    transformLocalScaleArray = bm.localScaleArray.GetNativeArray(),

                    attributes = vm.attributes.GetNativeArray(),
                    depthArray = vm.vertexDepths.GetNativeArray(),
                    localPositions = vm.localPositions.GetNativeArray(),
                    localNormals = vm.localNormals.GetNativeArray(),
                    localTangents = vm.localTangents.GetNativeArray(),
                    boneWeights = vm.boneWeights.GetNativeArray(),
                    skinBoneTransformIndices = vm.skinBoneTransformIndices.GetNativeArray(),
                    skinBoneBindPoses = vm.skinBoneBindPoses.GetNativeArray(),
                    positions = vm.positions.GetNativeArray(),
                    rotations = vm.rotations.GetNativeArray(),
                    vertexBindPoseRotations = vm.vertexBindPoseRotations.GetNativeArray(),
                    vertexDepths = vm.vertexDepths.GetNativeArray(),
                    vertexRootIndices = vm.vertexRootIndices.GetNativeArray(),
                    vertexParentIndices = vm.vertexParentIndices.GetNativeArray(),
                    baseLineStartDataIndices = vm.baseLineStartDataIndices.GetNativeArray(),
                    baseLineDataCounts = vm.baseLineDataCounts.GetNativeArray(),
                    baseLineData = vm.baseLineData.GetNativeArray(),
                    vertexLocalPositions = vm.vertexLocalPositions.GetNativeArray(),
                    vertexLocalRotations = vm.vertexLocalRotations.GetNativeArray(),
                    vertexChildIndexArray = vm.vertexChildIndexArray.GetNativeArray(),
                    vertexChildDataArray = vm.vertexChildDataArray.GetNativeArray(),
                    baseLineFlags = vm.baseLineFlags.GetNativeArray(),
                    triangles = vm.triangles.GetNativeArray(),
                    triangleNormals = vm.triangleNormals.GetNativeArray(),
                    triangleTangents = vm.triangleTangents.GetNativeArray(),
                    uvs = vm.uv.GetNativeArray(),
                    vertexToTriangles = vm.vertexToTriangles.GetNativeArray(),
                    normalAdjustmentRotations = vm.normalAdjustmentRotations.GetNativeArray(),
                    vertexToTransformRotations = vm.vertexToTransformRotations.GetNativeArray(),
                    edges = vm.edges.GetNativeArray(),

                    nextPosArray = nextPosArray.GetNativeArray(),
                    oldPosArray = oldPosArray.GetNativeArray(),
                    oldRotArray = oldRotArray.GetNativeArray(),
                    basePosArray = basePosArray.GetNativeArray(),
                    baseRotArray = baseRotArray.GetNativeArray(),
                    oldPositionArray = oldPositionArray.GetNativeArray(),
                    oldRotationArray = oldRotationArray.GetNativeArray(),
                    velocityPosArray = velocityPosArray.GetNativeArray(),
                    dispPosArray = dispPosArray.GetNativeArray(),
                    velocityArray = velocityArray.GetNativeArray(),
                    realVelocityArray = realVelocityArray.GetNativeArray(),
                    frictionArray = frictionArray.GetNativeArray(),
                    staticFrictionArray = staticFrictionArray.GetNativeArray(),
                    collisionNormalArray = collisionNormalArray.GetNativeArray(),

                    colliderFlagArray = cm.flagArray.GetNativeArray(),
                    colliderCenterArray = cm.centerArray.GetNativeArray(),
                    colliderSizeArray = cm.sizeArray.GetNativeArray(),
                    colliderFramePositions = cm.framePositions.GetNativeArray(),
                    colliderFrameRotations = cm.frameRotations.GetNativeArray(),
                    colliderFrameScales = cm.frameScales.GetNativeArray(),
                    colliderOldFramePositions = cm.oldFramePositions.GetNativeArray(),
                    colliderOldFrameRotations = cm.oldFrameRotations.GetNativeArray(),
                    colliderNowPositions = cm.nowPositions.GetNativeArray(),
                    colliderNowRotations = cm.nowRotations.GetNativeArray(),
                    colliderOldPositions = cm.oldPositions.GetNativeArray(),
                    colliderOldRotations = cm.oldRotations.GetNativeArray(),
                    colliderWorkDataArray = cm.workDataArray.GetNativeArray(),
                    colliderMainColliderIndices = cm.mainColliderIndices.GetNativeArray(),

                    fixedArray = inertiaConstraint.fixedArray.GetNativeArray(),

                    distanceIndexArray = distanceConstraint.indexArray.GetNativeArray(),
                    distanceDataArray = distanceConstraint.dataArray.GetNativeArray(),
                    distanceDistanceArray = distanceConstraint.distanceArray.GetNativeArray(),

                    bendingTrianglePairArray = bendingConstraint.trianglePairArray.GetNativeArray(),
                    bendingRestAngleOrVolumeArray = bendingConstraint.restAngleOrVolumeArray.GetNativeArray(),
                    bendingSignOrVolumeArray = bendingConstraint.signOrVolumeArray.GetNativeArray(),

                    stepBasicPositionBuffer = stepBasicPositionBuffer,
                    stepBasicRotationBuffer = stepBasicRotationBuffer,

                    tempVectorBufferA = tempVectorBufferA,
                    tempVectorBufferB = tempVectorBufferB,
                    tempCountBuffer = tempCountBuffer,
                    tempFloatBufferA = tempFloatBufferA,
                    tempRotationBufferA = tempRotationBufferA,
                    tempRotationBufferB = tempRotationBufferB,
                };
                normalClothJobHandle = normalJob.Schedule(normalClothTeamCount, 1, jobHandle);
            }

            jobHandle = JobHandle.CombineDependencies(splitClothJobHandle, normalClothJobHandle);

            if (MagicaManager.Team.MappingCount > 0)
            {
                var job1 = vm.PostMappingMeshUpdateBatchSchedule(jobHandle, workerCount);

                var job2 = bm.WriteTransformSchedule(jobHandle);

                jobHandle = JobHandle.CombineDependencies(job1, job2);
            }
            else
            {
                jobHandle = bm.WriteTransformSchedule(jobHandle);
            }

            return jobHandle;
        }

        public void InformationLog(StringBuilder allsb)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine($"========== Simulation Manager ==========");
            if (IsValid() == false)
            {
                sb.AppendLine($"Simulation Manager. Invalid");
            }
            else
            {
                sb.AppendLine($"Simulation Manager. Particle:{ParticleCount}");
                sb.AppendLine($"  -teamIdArray:{teamIdArray.ToSummary()}");
                sb.AppendLine($"  -nextPosArray:{nextPosArray.ToSummary()}");
                sb.AppendLine($"  -oldPosArray:{oldPosArray.ToSummary()}");
                sb.AppendLine($"  -oldRotArray:{oldRotArray.ToSummary()}");
                sb.AppendLine($"  -basePosArray:{basePosArray.ToSummary()}");
                sb.AppendLine($"  -baseRotArray:{baseRotArray.ToSummary()}");
                sb.AppendLine($"  -oldPositionArray:{oldPositionArray.ToSummary()}");
                sb.AppendLine($"  -oldRotationArray:{oldRotationArray.ToSummary()}");
                sb.AppendLine($"  -velocityPosArray:{velocityPosArray.ToSummary()}");
                sb.AppendLine($"  -dispPosArray:{dispPosArray.ToSummary()}");
                sb.AppendLine($"  -velocityArray:{velocityArray.ToSummary()}");
                sb.AppendLine($"  -realVelocityArray:{realVelocityArray.ToSummary()}");
                sb.AppendLine($"  -frictionArray:{frictionArray.ToSummary()}");
                sb.AppendLine($"  -staticFrictionArray:{staticFrictionArray.ToSummary()}");
                sb.AppendLine($"  -collisionNormalArray:{collisionNormalArray.ToSummary()}");

                sb.Append(distanceConstraint.ToString());
                sb.Append(bendingConstraint.ToString());
                sb.Append(angleConstraint.ToString());
                sb.Append(inertiaConstraint.ToString());
                sb.Append(colliderCollisionConstraint.ToString());
                sb.Append(selfCollisionConstraint.ToString());

                sb.AppendLine($"[Buffer]");
                sb.AppendLine($"  -stepBasicPositionBuffer:{(stepBasicPositionBuffer.IsCreated ? stepBasicPositionBuffer.Length : 0)}");
                sb.AppendLine($"  -stepBasicRotationBuffer:{(stepBasicRotationBuffer.IsCreated ? stepBasicRotationBuffer.Length : 0)}");
                sb.AppendLine($"  -tempVectorBufferA:{(tempVectorBufferA.IsCreated ? tempVectorBufferA.Length : 0)}");
                sb.AppendLine($"  -tempVectorBufferB:{(tempVectorBufferB.IsCreated ? tempVectorBufferB.Length : 0)}");
                sb.AppendLine($"  -tempCountBuffer:{(tempCountBuffer.IsCreated ? tempCountBuffer.Length : 0)}");
                sb.AppendLine($"  -tempFloatBufferA:{(tempFloatBufferA.IsCreated ? tempFloatBufferA.Length : 0)}");
                sb.AppendLine($"  -tempRotationBufferA:{(tempRotationBufferA.IsCreated ? tempRotationBufferA.Length : 0)}");
                sb.AppendLine($"  -tempRotationBufferB:{(tempRotationBufferB.IsCreated ? tempRotationBufferB.Length : 0)}");

                sb.AppendLine();
            }
            sb.AppendLine();
            Debug.Log(sb.ToString());
            allsb.Append(sb);
        }
    }
}
