// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using System;
using System.Text;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Serialization;

namespace MagicaCloth2
{
    public class InertiaConstraint : IDisposable
    {
        public enum TeleportMode
        {
            None = 0,

            Reset = 1,

            Keep = 2,
        }

        [System.Serializable]
        public class SerializeData : IDataValidate
        {
            public Transform anchor;

            [Range(0.0f, 1.0f)]
            public float anchorInertia;


            [FormerlySerializedAs("movementInertia")]
            [Range(0.0f, 1.0f)]
            public float worldInertia;

            [Range(0.0f, 1.0f)]
            public float movementInertiaSmoothing;

            public CheckSliderSerializeData movementSpeedLimit;

            public CheckSliderSerializeData rotationSpeedLimit;

            [Range(0.0f, 1.0f)]
            public float localInertia;

            public CheckSliderSerializeData localMovementSpeedLimit;

            public CheckSliderSerializeData localRotationSpeedLimit;

            [Range(0.0f, 1.0f)]
            public float depthInertia;

            [Range(0.0f, 1.0f)]
            public float centrifualAcceleration;

            public CheckSliderSerializeData particleSpeedLimit;

            public TeleportMode teleportMode;

            public float teleportDistance;

            public float teleportRotation;

            public SerializeData()
            {
                anchor = null;
                anchorInertia = 0.0f;
                worldInertia = 1.0f;
                movementInertiaSmoothing = 0.4f;
                movementSpeedLimit = new CheckSliderSerializeData(true, 5.0f);
                rotationSpeedLimit = new CheckSliderSerializeData(true, 720.0f);
                localInertia = 1.0f;
                localMovementSpeedLimit = new CheckSliderSerializeData(false, 5.0f);
                localRotationSpeedLimit = new CheckSliderSerializeData(false, 720.0f);
                depthInertia = 0.0f;
                centrifualAcceleration = 0.0f;
                particleSpeedLimit = new CheckSliderSerializeData(true, 4.0f);
                teleportMode = TeleportMode.None;
                teleportDistance = 0.5f;
                teleportRotation = 90.0f;
            }

            public SerializeData Clone()
            {
                return new SerializeData()
                {
                    anchor = anchor,
                    anchorInertia = anchorInertia,
                    worldInertia = worldInertia,
                    movementInertiaSmoothing = movementInertiaSmoothing,
                    movementSpeedLimit = movementSpeedLimit.Clone(),
                    rotationSpeedLimit = rotationSpeedLimit.Clone(),
                    localInertia = localInertia,
                    localMovementSpeedLimit = localMovementSpeedLimit.Clone(),
                    localRotationSpeedLimit = localRotationSpeedLimit.Clone(),
                    depthInertia = depthInertia,
                    centrifualAcceleration = centrifualAcceleration,
                    particleSpeedLimit = particleSpeedLimit.Clone(),
                    teleportMode = teleportMode,
                    teleportDistance = teleportDistance,
                    teleportRotation = teleportRotation,
                };
            }

            public void DataValidate()
            {
                anchorInertia = Mathf.Clamp01(anchorInertia);
                worldInertia = Mathf.Clamp01(worldInertia);
                movementInertiaSmoothing = Mathf.Clamp01(movementInertiaSmoothing);
                movementSpeedLimit.DataValidate(0.0f, Define.System.MaxMovementSpeedLimit);
                rotationSpeedLimit.DataValidate(0.0f, Define.System.MaxRotationSpeedLimit);
                localInertia = Mathf.Clamp01(localInertia);
                localMovementSpeedLimit.DataValidate(0.0f, Define.System.MaxMovementSpeedLimit);
                localRotationSpeedLimit.DataValidate(0.0f, Define.System.MaxRotationSpeedLimit);
                centrifualAcceleration = Mathf.Clamp01(centrifualAcceleration);
                depthInertia = Mathf.Clamp01(depthInertia);
                particleSpeedLimit.DataValidate(0.0f, Define.System.MaxParticleSpeedLimit);
                teleportDistance = Mathf.Max(teleportDistance, 0.0f);
                teleportRotation = Mathf.Max(teleportRotation, 0.0f);
            }
        }

        public struct InertiaConstraintParams
        {
            public float anchorInertia;

            public float worldInertia;

            public float movementInertiaSmoothing;

            public float movementSpeedLimit;

            public float rotationSpeedLimit;

            public float localInertia;

            public float localMovementSpeedLimit;

            public float localRotationSpeedLimit;

            public float depthInertia;

            public float centrifualAcceleration;

            public float particleSpeedLimit;

            public TeleportMode teleportMode;

            public float teleportDistance;

            public float teleportRotation;

            public void Convert(SerializeData sdata)
            {
                anchorInertia = sdata.anchorInertia;
                worldInertia = sdata.worldInertia;
                movementInertiaSmoothing = sdata.movementInertiaSmoothing;
                movementSpeedLimit = sdata.movementSpeedLimit.GetValue(-1);
                rotationSpeedLimit = sdata.rotationSpeedLimit.GetValue(-1);
                localInertia = sdata.localInertia;
                localMovementSpeedLimit = sdata.localMovementSpeedLimit.GetValue(-1);
                localRotationSpeedLimit = sdata.localRotationSpeedLimit.GetValue(-1);
                depthInertia = sdata.depthInertia;
                centrifualAcceleration = sdata.centrifualAcceleration;
                particleSpeedLimit = sdata.particleSpeedLimit.GetValue(-1);
                teleportMode = sdata.teleportMode;
                teleportDistance = sdata.teleportDistance;
                teleportRotation = sdata.teleportRotation;
            }
        }

        [System.Serializable]
        public struct CenterData
        {
            public float3 anchorPosition;
            public quaternion anchorRotation;

            public float3 oldAnchorPosition;
            public quaternion oldAnchorRotation;

            public float3 anchorComponentLocalPosition;

            public int centerTransformIndex;

            public float3 componentWorldPosition;
            public quaternion componentWorldRotation;
            public float3 componentWorldScale;

            public float3 oldComponentWorldPosition;
            public quaternion oldComponentWorldRotation;
            public float3 oldComponentWorldScale;

            public float3 frameComponentShiftVector;
            public quaternion frameComponentShiftRotation;

            public float frameMovingSpeed;
            public float3 frameMovingDirection;

            public float3 frameWorldPosition;
            public quaternion frameWorldRotation;
            public float3 frameWorldScale;
            public float3 frameLocalPosition;

            public float3 oldFrameWorldPosition;
            public quaternion oldFrameWorldRotation;
            public float3 oldFrameWorldScale;

            public float3 nowWorldPosition;
            public quaternion nowWorldRotation;

            public float3 oldWorldPosition;
            public quaternion oldWorldRotation;

            public float stepMoveInertiaRatio;

            public float stepRotationInertiaRatio;

            public float3 stepVector;

            public quaternion stepRotation;

            public float3 inertiaVector;

            public quaternion inertiaRotation;

            public float stepMovingSpeed;

            public float3 stepMovingDirection;

            public float angularVelocity;

            public float3 rotationAxis;

            public float3 initLocalGravityDirection;

            public float3 smoothingVelocity;

            public float4x4 negativeScaleMatrix;

            internal void Initialize()
            {
                anchorRotation = quaternion.identity;
                oldAnchorRotation = quaternion.identity;

                componentWorldRotation = quaternion.identity;
                componentWorldScale = 1;
                oldComponentWorldRotation = quaternion.identity;
                oldComponentWorldScale = 1;
                frameComponentShiftRotation = quaternion.identity;

                frameWorldRotation = quaternion.identity;
                oldFrameWorldRotation = quaternion.identity;
                nowWorldRotation = quaternion.identity;
                oldWorldRotation = quaternion.identity;
                stepRotation = quaternion.identity;
            }
        }

        [System.Serializable]
        public class ConstraintData
        {
            public ResultCode result;
            public CenterData centerData;
            public float3 initLocalGravityDirection;
        }

        internal ExNativeArray<ushort> fixedArray;

        public InertiaConstraint()
        {
            fixedArray = new ExNativeArray<ushort>(0, true);
        }

        public void Dispose()
        {
            fixedArray?.Dispose();
            fixedArray = null;
        }

        public override string ToString()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine($"[InertiaConstraint]");
            sb.AppendLine($"  -fixedArray:{fixedArray.ToSummary()}");

            return sb.ToString();
        }

        public static ConstraintData CreateData(VirtualMesh proxyMesh, in ClothParameters parameters)
        {
            var constraintData = new ConstraintData();

            try
            {
                var cdata = new CenterData();
                cdata.Initialize();
                cdata.centerTransformIndex = proxyMesh.centerTransformIndex;
                constraintData.centerData = cdata;

                float3 nor = 0;
                float3 tan = 0;
                int ccnt = proxyMesh.CenterFixedPointCount;
                if (ccnt > 0)
                {
                    for (int i = 0; i < ccnt; i++)
                    {
                        int fixedIndex = proxyMesh.centerFixedList[i];

                        var lnor = proxyMesh.localNormals[fixedIndex];
                        var ltan = proxyMesh.localTangents[fixedIndex];
                        var lrot = MathUtility.ToRotation(lnor, ltan);
                        var bindRot = proxyMesh.vertexBindPoseRotations[fixedIndex];
                        var q = math.mul(lrot, bindRot);
                        nor += MathUtility.ToNormal(q);
                        tan += MathUtility.ToTangent(q);
                    }
                }

                float3 localGravityDirection = new float3(0, -1, 0);
                if (ccnt > 0)
                {
                    var rot = MathUtility.ToRotation(math.normalize(nor), math.normalize(tan));
                    var irot = math.inverse(rot);
                    localGravityDirection = math.mul(irot, parameters.worldGravityDirection);
                }
                constraintData.initLocalGravityDirection = localGravityDirection;

                constraintData.result.SetSuccess();

            }
            catch (Exception exception)
            {
                Debug.LogError(exception);
                constraintData.result.SetError(Define.Result.Constraint_CreateInertiaException);
                throw;
            }
            finally
            {
            }

            return constraintData;
        }

        internal void Register(ClothProcess cprocess)
        {
            ref var tdata = ref MagicaManager.Team.GetTeamDataRef(cprocess.TeamId);
            ref var cdata = ref MagicaManager.Team.centerDataArray.GetRef(cprocess.TeamId);
            cdata.centerTransformIndex = tdata.centerTransformIndex;

            cdata.initLocalGravityDirection = cprocess.inertiaConstraintData.initLocalGravityDirection;

            var c = new DataChunk();
            if (cprocess.ProxyMeshContainer.shareVirtualMesh.CenterFixedPointCount > 0)
            {
                c = fixedArray.AddRange(cprocess.ProxyMeshContainer.shareVirtualMesh.centerFixedList);
            }
            tdata.fixedDataChunk = c;
        }

        internal void Exit(ClothProcess cprocess)
        {
            if (cprocess != null && cprocess.TeamId > 0)
            {
                ref var tdata = ref MagicaManager.Team.GetTeamDataRef(cprocess.TeamId);

                fixedArray.Remove(tdata.fixedDataChunk);
                tdata.fixedDataChunk.Clear();
            }
        }
    }
}
