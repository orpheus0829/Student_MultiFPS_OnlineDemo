using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace GunDemo.Tests
{
    public sealed class BombDropPlayModeTests
    {
        [Test]
        public void PlacedBombUsesSharedDropPoseWithoutThrowVelocity()
        {
            System.Type bombType = System.Type.GetType("BombEntity, Assembly-CSharp");
            System.Type playerType = System.Type.GetType("PlayerInfo, Assembly-CSharp");
            System.Type placementType = System.Type.GetType(
                "WorldDropPlacement, Assembly-CSharp");
            Assert.That(bombType, Is.Not.Null);
            Assert.That(playerType, Is.Not.Null);
            Assert.That(placementType, Is.Not.Null);

            GameObject carrier = new GameObject("测试 C4 携带者");
            GameObject bombObject = new GameObject("测试 C4");
            try
            {
                Component player = carrier.AddComponent(playerType);
                bombObject.AddComponent<BoxCollider>();
                bombObject.AddComponent<Rigidbody>();
                Component bomb = bombObject.AddComponent(bombType);
                Assert.That((bool)bombType.GetMethod("TryPickUp").Invoke(bomb,
                    new object[] { player }), Is.True);

                Vector3 euler = new Vector3(45f, 45f, 45f);
                object placement = placementType.GetMethod("Place").Invoke(null,
                    new object[] { Vector3.up * 2f, Quaternion.identity, euler });
                MethodInfo drop = bombType.GetMethod("TryDrop",
                    new[] { placementType });
                Assert.That((bool)drop.Invoke(bomb, new[] { placement }), Is.True);
                Assert.That(Quaternion.Angle(bombObject.transform.rotation,
                    Quaternion.Euler(euler)), Is.LessThan(0.1f));
                Assert.That(bombObject.GetComponent<Rigidbody>().linearVelocity,
                    Is.EqualTo(Vector3.zero));
            }
            finally
            {
                Object.DestroyImmediate(bombObject);
                Object.DestroyImmediate(carrier);
            }
        }
    }
}
