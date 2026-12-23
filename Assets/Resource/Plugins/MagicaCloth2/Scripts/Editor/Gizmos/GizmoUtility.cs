// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;

namespace MagicaCloth2
{
    public static class GizmoUtility
    {
        public static readonly Color ColorCollider = new Color(0.0f, 1.0f, 0.0f);
        public static readonly Color ColorSymmetryCollider = new Color(0.0f, 1.0f, 1.0f);
        public static readonly Color ColorNonSelectedCollider = new Color(0.5f, 0.3f, 0.0f);
        public static readonly Color ColorSkinningBone = new Color(1.0f, 0.5f, 0.0f);
        public static readonly Color ColorWindZone = new Color(1f, 1f, 1f);
        public static readonly Color ColorWindArrow = new Color(1f, 1f, 0f);

        public static readonly Quaternion FlipZ = Quaternion.AngleAxis(180.0f, Vector3.up);

        public static void SetColor(Color col, bool useHandles)
        {
            if (useHandles)
                Handles.color = col;
            else
                Gizmos.color = col;
        }

        public static void DrawSphere(Vector3 pos, float radius, bool useHandles)
        {
            if (useHandles)
            {
                Handles.SphereHandleCap(0, pos, Quaternion.identity, radius * 2, EventType.Repaint);
            }
            else
                Gizmos.DrawSphere(pos, radius);
        }

        public static void DrawWireSphere(Vector3 pos, Quaternion rot, float radius, Quaternion camRot, bool useHandles)
        {
            if (useHandles)
            {
                Handles.CircleHandleCap(0, pos, camRot, radius, EventType.Repaint);
                Handles.CircleHandleCap(0, pos, rot, radius, EventType.Repaint);
                Handles.CircleHandleCap(0, pos, rot * Quaternion.Euler(90, 0, 0), radius, EventType.Repaint);
                Handles.CircleHandleCap(0, pos, rot * Quaternion.Euler(0, 90, 0), radius, EventType.Repaint);
            }
            else
                Gizmos.DrawWireSphere(pos, radius);
        }

        public static void DrawSimpleWireSphere(Vector3 pos, float radius, Quaternion camRot, bool useHandles)
        {
            if (useHandles)
            {
                Handles.CircleHandleCap(0, pos, camRot, radius, EventType.Repaint);
            }
            else
                Gizmos.DrawWireSphere(pos, radius);
        }

        public static void DrawLine(Vector3 from, Vector3 to, bool useHandles)
        {
            if (useHandles)
                Handles.DrawLine(from, to);
            else
                Gizmos.DrawLine(from, to);
        }

        public static void DrawWireCapsule(Vector3 pos, Quaternion rot, Vector3 dir, Vector3 up, float sradius, float eradius, float len, bool alignedCenter, Quaternion camRot, bool useHandles)
        {
            if (useHandles)
            {
                float slen = alignedCenter ? len * 0.5f : 0.0f;
                float elen = alignedCenter ? len * 0.5f : (len - sradius);
                slen = Mathf.Max(slen - sradius, 0.0f);
                elen = Mathf.Max(elen - eradius, 0.0f);
                Vector3 sl = dir * slen;
                Vector3 el = -dir * elen;

                var spos = pos + rot * sl;
                var epos = pos + rot * el;

                DrawWireSphere(spos, rot, sradius, camRot, true);
                DrawWireSphere(epos, rot, eradius, camRot, true);

                for (int i = 0; i < 360; i += 45)
                {
                    var q = Quaternion.AngleAxis(i, dir);
                    var up1 = q * (up * sradius);
                    var up2 = q * (up * eradius);
                    Handles.DrawLine(spos + up1, epos + up2);
                }
            }
            else
            {

            }
        }



        public static void DrawWireCube(Vector3 pos, Quaternion rot, Vector3 size, bool useHandles)
        {
            if (useHandles)
            {
                Handles.DrawWireCube(pos, size);
            }
            else
            {
                Gizmos.DrawWireCube(pos, size);
            }
        }

        public static void DrawCross(Vector3 pos, Quaternion rot, float size, bool useHandles)
        {
            if (useHandles)
            {
                Handles.color = Color.red;
                Handles.DrawLine(pos, pos + rot * Vector3.right * size);
                Handles.color = Color.green;
                Handles.DrawLine(pos, pos + rot * Vector3.up * size);
                Handles.color = Color.blue;
                Handles.DrawLine(pos, pos + rot * Vector3.forward * size);
            }
            else
            {
                Gizmos.color = Color.red;
                Gizmos.DrawLine(pos, pos + rot * Vector3.right * size);
                Gizmos.color = Color.green;
                Gizmos.DrawLine(pos, pos + rot * Vector3.up * size);
                Gizmos.color = Color.blue;
                Gizmos.DrawLine(pos, pos + rot * Vector3.forward * size);
            }
        }

        public static void DrawCollider(ColliderComponent collider, Quaternion camRot, bool selected)
        {
            if (collider == null)
                return;

            Handles.color = selected ? ColorCollider : ColorCollider * 0.5f;

            var ct = collider.transform;
            float3 cpos = ct.position;
            quaternion crot = ct.rotation;
            float3 cscl = ct.lossyScale;
            float3 sclSign = math.sign(cscl);
            cpos += math.mul(crot, collider.center * sclSign) * cscl * sclSign;
            var camRotN = Quaternion.Inverse(crot) * camRot;
            DrawColliderInternal(collider, camRotN, cpos, crot, cscl, 1.0f);

            ColliderSymmetryMode? smode = ColliderSymmetryMode.None;
            Transform symmetryParent = null;
            if (EditorApplication.isPlaying)
            {
                smode = collider.ActiveSymmetryMode;
                symmetryParent = collider.ActiveSymmetryTarget;
            }
            if (smode.HasValue == false || smode == ColliderSymmetryMode.None)
                smode = collider.CalcSymmetryMode(out symmetryParent);
            if (smode != ColliderSymmetryMode.None && symmetryParent)
            {
                float3 lpos = ct.localPosition;
                float3 lerot = MathUtility.ToEuler(ct.localRotation);
                float3 lscl = ct.localScale;
                float3 center = collider.center;
                switch (smode)
                {
                    case ColliderSymmetryMode.X_Symmetry:
                        lpos.x = -lpos.x;
                        center.x = -center.x;
                        lerot.y = -lerot.y;
                        lerot.z = -lerot.z;
                        break;
                    case ColliderSymmetryMode.Y_Symmetry:
                        lpos.y = -lpos.y;
                        center.y = -center.y;
                        lerot.x = -lerot.x;
                        lerot.z = -lerot.z;
                        break;
                    case ColliderSymmetryMode.Z_Symmetry:
                        lpos.z = -lpos.z;
                        center.z = -center.z;
                        lerot.x = -lerot.x;
                        lerot.y = -lerot.y;
                        break;
                    case ColliderSymmetryMode.XYZ_Symmetry:
                        lpos = -lpos;
                        center = -center;
                        break;
                    default:
                        return;
                }

                float direction = 1.0f;
                if (collider is MagicaCapsuleCollider)
                {
                    var ccol = collider as MagicaCapsuleCollider;
                    if (smode == ColliderSymmetryMode.X_Symmetry && ccol.direction == MagicaCapsuleCollider.Direction.X)
                        direction = -1.0f;
                    else if (smode == ColliderSymmetryMode.Y_Symmetry && ccol.direction == MagicaCapsuleCollider.Direction.Y)
                        direction = -1.0f;
                    else if (smode == ColliderSymmetryMode.Z_Symmetry && ccol.direction == MagicaCapsuleCollider.Direction.Z)
                        direction = -1.0f;
                    else if (smode == ColliderSymmetryMode.XYZ_Symmetry)
                        direction = -1.0f;
                }
                else if (collider is MagicaPlaneCollider)
                {
                    switch (smode)
                    {
                        case ColliderSymmetryMode.Y_Symmetry:
                        case ColliderSymmetryMode.XYZ_Symmetry:
                            direction = -1.0f;
                            break;
                    }
                }

                float3 ppos = symmetryParent.position;
                quaternion prot = symmetryParent.rotation;
                float3 pscl = symmetryParent.lossyScale;

                sclSign = math.sign(pscl);
                float3 sclEulerSign = 1;
                if (pscl.x < 0 || pscl.y < 0 || pscl.z < 0)
                    sclEulerSign = sclSign * -1;

                float3 wpos = MathUtility.TransformPoint(lpos, ppos, prot, pscl);
                quaternion wrot = math.mul(prot, quaternion.Euler(math.radians(lerot * sclEulerSign)));
                float3 wscl = pscl * lscl;
                wpos += math.mul(wrot, center * sclSign) * wscl * sclSign;

                var camRotS = Quaternion.Inverse(wrot) * camRot;

                Handles.color = selected ? ColorSymmetryCollider : ColorSymmetryCollider * 0.5f;
                DrawColliderInternal(collider, camRotS, wpos, wrot, wscl, direction);
            }
        }

        static void DrawColliderInternal(ColliderComponent collider, Quaternion camRot, Vector3 cpos, Quaternion crot, Vector3 cscl, float direction)
        {
            var size = collider.GetSize();
            Handles.matrix = Matrix4x4.TRS(cpos, crot, cscl);
            if (collider is MagicaSphereCollider)
            {
                DrawWireSphere(Vector3.zero, Quaternion.identity, size.x, camRot, true);
            }
            else if (collider is MagicaPlaneCollider)
            {
                DrawWireCube(Vector3.zero, Quaternion.identity, new Vector3(1.0f, 0.0f, 1.0f) * 1.0f, true);
                DrawLine(Vector3.zero, 0.25f * direction * Vector3.up, true);
            }
            else if (collider is MagicaCapsuleCollider)
            {
                var c = collider as MagicaCapsuleCollider;
                var ldir = c.GetLocalDir() * direction;
                var lup = c.GetLocalUp();
                DrawWireCapsule(Vector3.zero, Quaternion.identity, ldir, lup, size.x, size.y, size.z, c.alignedOnCenter, camRot, true);
            }
        }

        public static void DrawWireCapsule(
            Vector3 pos, Quaternion rot, Vector3 scl,
            Vector3 ldir, Vector3 lup,
            float length, float startRadius, float endRadius,
            bool resetMatrix = true
            )
        {
            Gizmos.matrix = Matrix4x4.TRS(pos, rot, scl);
            float slen = length * 0.5f;
            float elen = length * 0.5f;
            slen = Mathf.Max(slen - startRadius, 0.0f);
            elen = Mathf.Max(elen - endRadius, 0.0f);
            var sl = ldir * slen;
            var el = -ldir * elen;
            Gizmos.DrawWireSphere(sl, startRadius);
            Gizmos.DrawWireSphere(el, endRadius);

            for (int i = 0; i < 360; i += 45)
            {
                var q = Quaternion.AngleAxis(i, ldir);
                var up1 = q * (lup * startRadius);
                var up2 = q * (lup * endRadius);
                Gizmos.DrawLine(sl + up1, el + up2);
            }

            Gizmos.matrix = Matrix4x4.TRS(pos, rot * Quaternion.AngleAxis(45, ldir), scl);
            Gizmos.DrawWireSphere(sl, startRadius);
            Gizmos.DrawWireSphere(el, endRadius);

            if (resetMatrix)
                Gizmos.matrix = Matrix4x4.identity;
        }

        public static void DrawWireSphere(
            Vector3 pos, Quaternion rot, Vector3 scl, float radius,
            bool drawSphere, bool drawAxis,
            bool resetMatrix = true)
        {
            Gizmos.matrix = Matrix4x4.TRS(pos, rot, scl);

            if (drawSphere)
                Gizmos.DrawWireSphere(Vector3.zero, radius);

            if (drawAxis)
            {
                const float axisRadius = 0.03f;
                Gizmos.color = Color.red;
                Gizmos.DrawLine(Vector3.zero, Vector3.right * axisRadius);
                Gizmos.color = Color.green;
                Gizmos.DrawLine(Vector3.zero, Vector3.up * axisRadius);
                Gizmos.color = Color.blue;
                Gizmos.DrawLine(Vector3.zero, Vector3.forward * axisRadius);
            }


            if (resetMatrix)
                Gizmos.matrix = Matrix4x4.identity;
        }

#if false
        public static void DrawWireCube(Vector3 pos, Quaternion rot, Vector3 size, bool resetMatrix = true)
        {
            Gizmos.matrix = Matrix4x4.TRS(pos, rot, Vector3.one);
            Gizmos.DrawWireCube(Vector3.zero, size);
            if (resetMatrix)
                Gizmos.matrix = Matrix4x4.identity;
        }
#endif

        public static void DrawWireCone(Vector3 pos, Quaternion rot, float length, float radius, int div = 8)
        {
            Gizmos.matrix = Matrix4x4.TRS(pos, rot, Vector3.one);
            var epos = Vector3.forward * length;
            Vector3 oldpos = epos;
            for (int i = 0; i < div; i++)
            {
                float t = (float)i / (float)div;
                var q = Quaternion.AngleAxis(t * 360.0f, Vector3.forward);
                var x = q * Vector3.right * radius;
                Gizmos.DrawLine(Vector3.zero, epos + x);
                Gizmos.DrawLine(epos, epos + x);

                if (i > 0)
                    Gizmos.DrawLine(oldpos, epos + x);

                oldpos = epos + x;
            }

            Gizmos.DrawLine(oldpos, epos + Vector3.right * radius);


            Gizmos.matrix = Matrix4x4.identity;
        }

        public static void DrawWireArrow(Vector3 pos, Quaternion rot, Vector3 size, bool cross = false)
        {
            Handles.matrix = Matrix4x4.TRS(pos, rot, size);

            Vector3[] points = new Vector3[]
            {
                new Vector3(0.0f, 0.0f, -1.0f),
                new Vector3(0.0f, 0.5f, -1.0f),
                new Vector3(0.0f, 0.5f, 0.0f),
                new Vector3(0.0f, 1.0f, 0.0f),
                new Vector3(0.0f, 0.0f, 1.0f),
            };

            float addAngle = cross ? 90.0f : 180.0f;
            int loop = cross ? 4 : 2;

            for (int j = 0; j < loop; j++)
            {
                for (int i = 0; i < points.Length - 1; i++)
                {
                    Handles.DrawLine(points[i], points[i + 1]);
                }

                rot = rot * Quaternion.AngleAxis(addAngle, Vector3.forward);
                Handles.matrix = Matrix4x4.TRS(pos, rot, size);
            }

            Handles.matrix = Matrix4x4.identity;
        }

        public static void DrawAxis(Vector3 pos, Quaternion rot, float size, bool resetMatrix = true)
        {
            Gizmos.matrix = Matrix4x4.TRS(pos, rot, Vector3.one);
            Gizmos.color = Color.red;
            Gizmos.DrawRay(Vector3.zero, Vector3.right * size);
            Gizmos.color = Color.green;
            Gizmos.DrawRay(Vector3.zero, Vector3.up * size);
            Gizmos.color = Color.blue;
            Gizmos.DrawRay(Vector3.zero, Vector3.forward * size);
            if (resetMatrix)
                Gizmos.matrix = Matrix4x4.identity;
        }

        public static void DrawBone(Vector3 pos, Vector3 tpos, float size)
        {
            var v = tpos - pos;
            var rot = Quaternion.FromToRotation(Vector3.forward, v);

            Gizmos.matrix = Matrix4x4.TRS(pos, rot, Vector3.one);
            Gizmos.color = ColorSkinningBone;

            Gizmos.DrawWireSphere(Vector3.zero, size);

            float bsize = size * 0.8f;
            float zoff = size;
            var gpos = Vector3.forward * v.magnitude;
            var p0 = new Vector3(bsize, bsize, zoff);
            var p1 = new Vector3(bsize, -bsize, zoff);
            var p2 = new Vector3(-bsize, -bsize, zoff);
            var p3 = new Vector3(-bsize, bsize, zoff);

            Gizmos.DrawLine(p0, gpos);
            Gizmos.DrawLine(p1, gpos);
            Gizmos.DrawLine(p2, gpos);
            Gizmos.DrawLine(p3, gpos);

            Gizmos.DrawLine(p0, p1);
            Gizmos.DrawLine(p1, p2);
            Gizmos.DrawLine(p2, p3);
            Gizmos.DrawLine(p3, p0);

            Gizmos.matrix = Matrix4x4.identity;
        }

        public static void ConeHandle(
            Vector3 pos, Quaternion rot, float size, float angle,
            Color coneColor, Color wireColor, float wireThickness = 1.0f,
            int controllId = 0
            )
        {

            float rad = Mathf.Deg2Rad * angle;
            float z = Mathf.Cos(rad);
            float xy = Mathf.Sin(rad);

            const float cosBaseScl = 1.0f / 0.94868329f;
            const float sinBaseScl = 1.0f / 0.31622775f;
            z *= cosBaseScl;
            xy *= sinBaseScl;

            float zoffset = size * 0.7f;


            Handles.matrix = Matrix4x4.TRS(pos, rot * FlipZ, new Vector3(xy, xy, z));

            Handles.color = coneColor;
            Vector3 offset = new Vector3(0.0f, 0.0f, -zoffset);
            Handles.ConeHandleCap(
                controllId,
                offset,
                Quaternion.identity,
                size,
                EventType.Repaint
            );

            Handles.color = wireColor;
            Handles.DrawWireDisc(
                new Vector3(0.0f, 0.0f, -size * 1.2f),
                Vector3.forward,
                size * (0.4f / 1.0f),
                wireThickness
                );

            const int div = 6;
            const float angStep = 360.0f / div;
            for (int i = 0; i < div; i++)
            {
                float ang = Mathf.Deg2Rad * i * angStep;
                float x = Mathf.Sin(ang);
                float y = Mathf.Cos(ang);
                x *= size * (0.4f / 1.0f);
                y *= size * (0.4f / 1.0f);
                Handles.DrawLine(Vector3.zero, new Vector3(x, y, -size * 1.2f), wireThickness);
            }

            Handles.matrix = Matrix4x4.identity;
        }

        public static void ArcHandle(
            Vector3 pos, Quaternion rot, float angle, float size, float wireThickness,
            Color arcColor1, Color arcColor2, Color wireColor
            )
        {
            var up = rot * Vector3.up;
            var right = rot * Vector3.right;
            var forward = rot * Vector3.forward;

            Handles.color = arcColor1;
            Handles.DrawSolidArc(pos, up, forward, angle, size);
            Handles.DrawSolidArc(pos, -up, forward, angle, size);

            Handles.color = arcColor2;
            Handles.DrawSolidArc(pos, right, forward, angle, size);
            Handles.DrawSolidArc(pos, -right, forward, angle, size);

            Handles.color = wireColor;
            Handles.DrawLine(pos, pos + forward * size, wireThickness);

        }

        public static void DrawWindZone(MagicaWindZone windZone, Quaternion camRot, bool selected)
        {
            if (windZone == null)
                return;

            Handles.matrix = windZone.transform.localToWorldMatrix;
            Handles.color = selected ? ColorWindZone : ColorWindZone * 0.5f;

            switch (windZone.mode)
            {
                case MagicaWindZone.Mode.GlobalDirection:
                    break;
                case MagicaWindZone.Mode.BoxDirection:
                    DrawWireCube(Vector3.zero, Quaternion.identity, windZone.size, true);
                    break;
                case MagicaWindZone.Mode.SphereDirection:
                case MagicaWindZone.Mode.SphereRadial:
                    camRot = Quaternion.Inverse(windZone.transform.rotation) * camRot;
                    DrawWireSphere(Vector3.zero, Quaternion.identity, windZone.radius, camRot, true);
                    break;
            }

            Handles.color = selected ? ColorWindArrow : ColorWindArrow * 0.5f;
            var pos = windZone.transform.position;
            const float gsize = 0.5f;
            if (windZone.IsDirection())
            {
                var rot = MathUtility.AxisQuaternion(windZone.GetWindDirection());
                DrawWireArrow(pos, rot, new Vector3(gsize, gsize, gsize * 2), true);
            }
            else if (windZone.IsRadial())
            {
                DrawLine(new Vector3(0, -gsize, 0), new Vector3(0, gsize, 0), true);
                DrawLine(new Vector3(-gsize, 0, 0), new Vector3(gsize, 0, 0), true);
                DrawLine(new Vector3(0, 0, -gsize), new Vector3(0, 0, gsize), true);
            }

            Handles.matrix = Matrix4x4.identity;
        }
    }
}
