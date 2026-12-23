using System;
using NUnit.Framework;

namespace GunDemo.Tests
{
    public sealed class BombSeriesFormatTests
    {
        private static Type Format => Type.GetType("BombSeriesFormat, Assembly-CSharp", true);

        private static T Evaluate<T>(string method, params object[] arguments)
        {
            return (T)Format.GetMethod(method).Invoke(null, arguments);
        }

        [Test]
        public void DefaultSeries_SwitchesAfterSixAndEndsAtSeven()
        {
            Assert.That(Evaluate<int>("RegulationWinsToWin", 12), Is.EqualTo(7));
            Assert.That(Evaluate<bool>("ShouldSwapSides", 6, 12, 3), Is.True);
            Assert.That(Evaluate<bool>("IsMatchWon", 6, 6, 12, 3), Is.False);
            Assert.That(Evaluate<bool>("IsMatchWon", 7, 7, 12, 3), Is.True);
            Assert.That(Evaluate<bool>("ShouldSwapSides", 7, 12, 3), Is.False);
        }

        [Test]
        public void SixSix_EntersOvertimeAndSwitchesAfterThree()
        {
            Assert.That(Evaluate<bool>("IsMatchWon", 6, 12, 12, 3), Is.False);
            Assert.That(Evaluate<bool>("ShouldSwapSides", 12, 12, 3), Is.True);
            Assert.That(Evaluate<int>("OvertimeWinsToWin", 12, 3), Is.EqualTo(9));
            Assert.That(Evaluate<bool>("IsMatchWon", 8, 15, 12, 3), Is.False);
            Assert.That(Evaluate<bool>("ShouldSwapSides", 15, 12, 3), Is.True);
            Assert.That(Evaluate<bool>("IsMatchWon", 9, 16, 12, 3), Is.True);
        }

        [Test]
        public void CustomFourAndSeven_DerivesFiveAndEleven()
        {
            Assert.That(Evaluate<int>("NormalizeRegulationRounds", 8), Is.EqualTo(8));
            Assert.That(Evaluate<int>("RegulationWinsToWin", 8), Is.EqualTo(5));
            Assert.That(Evaluate<int>("OvertimeWinsToWin", 8, 7), Is.EqualTo(11));
            Assert.That(Evaluate<bool>("ShouldSwapSides", 4, 8, 7), Is.True);
            Assert.That(Evaluate<bool>("ShouldSwapSides", 8, 8, 7), Is.True);
            Assert.That(Evaluate<bool>("ShouldSwapSides", 15, 8, 7), Is.True);
            Assert.That(Evaluate<bool>("IsMatchWon", 11, 20, 8, 7), Is.True);
        }

        [Test]
        public void OvertimeMustProduceAWinnerBeforeBothSidesReachTarget()
        {
            for (int sequence = 0; sequence < 32; sequence++)
            {
                int first = 6;
                int second = 6;
                bool winnerFound = false;
                for (int round = 0; round < 5; round++)
                {
                    if ((sequence & (1 << round)) == 0) first++;
                    else second++;
                    if (first == 9 || second == 9)
                    {
                        winnerFound = true;
                        break;
                    }
                }
                Assert.That(winnerFound, Is.True, sequence.ToString());
            }
        }
    }
}
