/*
 * Derived from Unity package
 * https://docs.unity3d.com/Packages/com.unity.editorcoroutines@0.0/api/Unity.EditorCoroutines.Editor.html
 */

namespace Meryel.UnityCodeAssist.Editor.EditorCoroutines
{
    public class EditorWaitForSeconds
    {
        public float WaitTime { get; }

        public EditorWaitForSeconds(float time)
        {
            WaitTime = time;
        }
    }
}