namespace EventHorizon.src.Util
{
    public static class AppVersion
    {
        // set in the Docker image by CI, e.g. "0.8 (b3c6b05)"; missing for local builds
        public static string Current { get; } =
            Environment.GetEnvironmentVariable("APP_VERSION") is { Length: > 0 } version ? version : "dev";
    }
}
