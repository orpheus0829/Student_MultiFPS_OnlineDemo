using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Playables;

namespace GunDemo.Tests
{
    public sealed class SavedReplayPreparationTests
    {
        private const string IntroTimelinePath =
            "Assets/Timelines/PostGame/HighlightHeroIntro.playable";

        [Test]
        public void SavedReplayIntroPreparation_EvaluatesAndPausesAtStart()
        {
            PlayableAsset timeline = AssetDatabase.LoadAssetAtPath<PlayableAsset>(IntroTimelinePath);
            Assert.That(timeline, Is.Not.Null);

            GameObject host = new GameObject("SavedReplayIntroPreparationTest");
            try
            {
                PlayableDirector director = host.AddComponent<PlayableDirector>();
                director.playableAsset = timeline;
                MethodInfo prepare = System.Type.GetType("MatchPostGameStage, Assembly-CSharp", true).GetMethod(
                    "PrepareDirectorAtStart",
                    BindingFlags.Static | BindingFlags.NonPublic);
                Assert.That(prepare, Is.Not.Null);

                bool prepared = (bool)prepare.Invoke(null, new object[] { director });

                Assert.That(prepared, Is.True);
                Assert.That(director.playableGraph.IsValid(), Is.True);
                Assert.That(director.state, Is.EqualTo(PlayState.Paused));
                Assert.That(director.time, Is.EqualTo(0d).Within(0.0001d));
            }
            finally
            {
                PlayableDirector director = host.GetComponent<PlayableDirector>();
                if (director) director.Stop();
                Object.DestroyImmediate(host);
            }
        }
    }
}
