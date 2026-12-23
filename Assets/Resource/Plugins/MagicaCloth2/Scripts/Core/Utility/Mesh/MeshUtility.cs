// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using UnityEngine;

namespace MagicaCloth2
{
    public static class MeshUtility
    {
        public static Mesh GetSharedMesh(Renderer ren)
        {
            if (ren == null)
                return null;

            if (ren is SkinnedMeshRenderer)
            {
                var sren = ren as SkinnedMeshRenderer;
                return sren.sharedMesh;
            }
            else
            {
                if (!ren.TryGetComponent<MeshFilter>(out var filter))
                {
                    Debug.LogError("Not found MeshFilter!");
                    return null;
                }

                return filter.sharedMesh;
            }
        }

        public static bool SetMesh(Renderer ren, Mesh mesh, Transform[] skinBones = null)
        {
            if (ren is SkinnedMeshRenderer)
            {
                var sren = ren as SkinnedMeshRenderer;
                sren.sharedMesh = mesh;

                if (skinBones != null && skinBones.Length > 0)
                    sren.bones = skinBones;
            }
            else
            {
                if (!ren.TryGetComponent<MeshFilter>(out var filter))
                {
                    Debug.LogError("Not found MeshFilter!");
                    return false;
                }

                filter.mesh = mesh;
            }

            return true;
        }

        public static int GetTransformCount(Renderer ren)
        {
            int tcnt = 0;

            if (ren)
            {
                tcnt++;

                if (ren is SkinnedMeshRenderer)
                {
                    var sren = ren as SkinnedMeshRenderer;

                    tcnt++;

                    tcnt += sren.bones?.Length ?? 0;
                }
            }

            return tcnt;
        }
    }
}
