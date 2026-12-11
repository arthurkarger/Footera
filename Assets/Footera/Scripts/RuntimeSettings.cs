using UnityEngine;

namespace Footera
{
    public static class RuntimeSettings
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Configure()
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 60;
            Time.fixedDeltaTime = 1f / 50f;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
        }
    }
}
