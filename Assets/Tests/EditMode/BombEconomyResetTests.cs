using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace GunDemo.Tests
{
    public sealed class BombEconomyResetTests
    {
        [Test]
        public void SideSwapReset_UsesConfiguredStartingMoneyForEveryAccount()
        {
            GameObject serviceObject = new GameObject("BombEconomyResetTests_Service");
            GameObject firstPlayerObject = new GameObject("BombEconomyResetTests_FirstPlayer");
            GameObject secondPlayerObject = new GameObject("BombEconomyResetTests_SecondPlayer");

            try
            {
                Type serviceType = GetRuntimeType("BombEconomyService");
                object service = serviceObject.AddComponent(serviceType);
                Type registryType = GetRuntimeType("ModeConfigRegistry");
                object registry = Activator.CreateInstance(registryType, new object[] { null });
                MethodInfo setNumber = registryType.GetMethod("Set", new[] { typeof(string), typeof(int) });
                Assert.That(setNumber, Is.Not.Null);
                Assert.That(setNumber.Invoke(registry, new object[] { "economy.startMoney", 1250 }), Is.True);
                serviceType.GetField("_registry", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(service, registry);

                Type playerType = GetRuntimeType("PlayerInfo");
                object firstPlayer = firstPlayerObject.AddComponent(playerType);
                object secondPlayer = secondPlayerObject.AddComponent(playerType);
                Type accountType = GetRuntimeType("BombEconomyService+Account");
                object firstAccount = Activator.CreateInstance(accountType);
                object secondAccount = Activator.CreateInstance(accountType);
                PropertyInfo money = accountType.GetProperty("Money");
                money.SetValue(firstAccount, 90);
                money.SetValue(secondAccount, 7300);

                int notificationCount = 0;
                Action<int> onChanged = value =>
                {
                    Assert.That(value, Is.EqualTo(1250));
                    notificationCount++;
                };
                EventInfo changed = accountType.GetEvent("Changed");
                changed.AddEventHandler(firstAccount, onChanged);
                changed.AddEventHandler(secondAccount, onChanged);

                IDictionary accounts = (IDictionary)serviceType.GetField(
                    "_accounts", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(service);
                accounts.Add(firstPlayer, firstAccount);
                accounts.Add(secondPlayer, secondAccount);

                serviceType.GetMethod("ResetAllAccountsToStartingMoney").Invoke(service, null);

                Assert.That(money.GetValue(firstAccount), Is.EqualTo(1250));
                Assert.That(money.GetValue(secondAccount), Is.EqualTo(1250));
                Assert.That(notificationCount, Is.EqualTo(2));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(secondPlayerObject);
                UnityEngine.Object.DestroyImmediate(firstPlayerObject);
                UnityEngine.Object.DestroyImmediate(serviceObject);
            }
        }

        private static Type GetRuntimeType(string typeName)
        {
            Type type = Type.GetType(typeName + ", Assembly-CSharp");
            Assert.That(type, Is.Not.Null, "Assembly-CSharp 中缺少类型: " + typeName);
            return type;
        }
    }
}
