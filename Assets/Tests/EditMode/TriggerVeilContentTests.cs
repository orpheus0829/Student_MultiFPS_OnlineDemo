using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace GunDemo.Tests
{
    public sealed class TriggerVeilContentTests
    {
        private const string PrefabPath =
            "Assets/Prefabs/Gameplay/MatchSetup/MatchPreparationZone.prefab";
        private const string MeshPath =
            "Assets/Resource/Effects/TriggerVeil/Meshes/MatchPreparationZone_BoxShell.asset";
        private const string MaterialPath =
            "Assets/Resource/Effects/TriggerVeil/M_TriggerVeil.mat";

        [Test]
        public void PreparationZoneKeepsPhysicsOnRootAndVisualColliderFree()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            Assert.That(prefab, Is.Not.Null, "缺少准备区结界 Prefab");

            BoxCollider trigger = prefab.GetComponent<BoxCollider>();
            Assert.That(trigger, Is.Not.Null, "准备区根物体缺少 BoxCollider");
            Assert.That(trigger.isTrigger, Is.True, "准备区 Collider 必须保持 Trigger");
            Assert.That(prefab.GetComponent("TriggerVeilVisual"), Is.Not.Null,
                "准备区根物体缺少 TriggerVeilVisual");

            Transform visualRoot = prefab.transform.Find("VeilVisual");
            Assert.That(visualRoot, Is.Not.Null, "缺少 VeilVisual 子物体");
            Assert.That(visualRoot.GetComponent<Collider>(), Is.Null,
                "VeilVisual 不允许携带任何 Collider");
            Assert.That(visualRoot.GetComponents<Component>().Length, Is.EqualTo(3),
                "VeilVisual 应只包含 Transform、MeshFilter、MeshRenderer");
            Assert.That(visualRoot.gameObject.activeSelf, Is.False,
                "准备区结界默认应隐藏，确认配置后再显示");
        }

        [Test]
        public void BoxShellIsSavedAssetWithoutTopOrBottom()
        {
            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
            Assert.That(mesh, Is.Not.Null, "方筒 Mesh 没有固化为 Asset");
            Assert.That(mesh.vertexCount, Is.EqualTo(16), "方筒应为四个独立侧面");
            Assert.That(mesh.triangles.Length, Is.EqualTo(24),
                "方筒只能包含四个侧面的八个三角形");
            Assert.That(mesh.bounds.size.x, Is.EqualTo(8f).Within(0.0001f));
            Assert.That(mesh.bounds.size.y, Is.EqualTo(2.5f).Within(0.0001f));
            Assert.That(mesh.bounds.size.z, Is.EqualTo(8f).Within(0.0001f));
        }

        [Test]
        public void VeilMaterialUsesRequiredTransparentShaderProperties()
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            Assert.That(material, Is.Not.Null, "缺少结界材质");
            Assert.That(material.shader, Is.Not.Null);
            Assert.That(material.shader.name, Is.EqualTo("GunDemo/World/TriggerVeil"));
            Assert.That(material.renderQueue, Is.EqualTo((int)RenderQueue.Transparent));

            string[] requiredProperties =
            {
                "_ColorDeep",
                "_ColorMain",
                "_ColorLight",
                "_ColorHot",
                "_ColorTint",
                "_NoiseScale",
                "_NoiseSpeed",
                "_EdgePower",
                "_AlphaBottom",
                "_AlphaTop",
                "_DistortAmount"
            };
            for (int i = 0; i < requiredProperties.Length; i++)
            {
                Assert.That(material.HasProperty(requiredProperties[i]), Is.True,
                    "结界 Shader 缺少参数 " + requiredProperties[i]);
            }

            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            MeshRenderer renderer = prefab.transform.Find("VeilVisual")
                .GetComponent<MeshRenderer>();
            Assert.That(renderer.shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off));
            Assert.That(renderer.receiveShadows, Is.False);
        }
    }
}
