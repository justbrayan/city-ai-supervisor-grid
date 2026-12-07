// Stand-in for the one UnityEngine API the EditMode tests use, so they can also run outside Unity.
namespace UnityEngine
{
    public static class Application
    {
        public static string streamingAssetsPath => System.Environment.GetEnvironmentVariable("STP_STREAMING_ASSETS") ?? "../../Assets/StreamingAssets";
    }
}
