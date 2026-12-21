using System.Reflection;
using System.Text.RegularExpressions;

namespace EventHorizon.src.Util
{
    public static class AppVersion
    {
        // e.g. "0.9 (b3c6b05)" for a release, "0.8+2 · feature/x (8a14d2a-dirty)" for a branch
        // two commits after 0.8 with uncommitted changes; "dev" when built without git
        public static string Current { get; } = Describe();

        private static string Describe()
        {
            var metadata = typeof(AppVersion).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                .GroupBy(attribute => attribute.Key)
                .ToDictionary(group => group.Key, group => group.First().Value);

            return Format(metadata.GetValueOrDefault("GitDescribe"), metadata.GetValueOrDefault("GitBranch"));
        }

        // describe: output of "git describe --tags --long --dirty --always",
        // i.e. "<tag>-<commits since tag>-g<commit>[-dirty]" or "<commit>[-dirty]" without tags
        public static string Format(string? describe, string? branch)
        {
            if (string.IsNullOrWhiteSpace(describe))
            {
                return "dev";
            }

            describe = describe.Trim();
            var dirty = describe.EndsWith("-dirty");
            if (dirty)
            {
                describe = describe[..^"-dirty".Length];
            }

            string? tag = null;
            var commit = describe;
            var match = Regex.Match(describe, @"^(?<tag>.+)-(?<since>\d+)-g(?<commit>[0-9a-f]+)$");
            var parts = new List<string>();

            if (match.Success)
            {
                tag = match.Groups["tag"].Value;
                commit = match.Groups["commit"].Value;
                var since = int.Parse(match.Groups["since"].Value);
                parts.Add(tag.TrimStart('v') + (since > 0 ? $"+{since}" : ""));
            }

            branch = branch?.Trim();
            if (!string.IsNullOrEmpty(branch) && branch != "HEAD" && branch != tag)
            {
                parts.Add(branch);
            }

            var source = commit + (dirty ? "-dirty" : "");
            return parts.Count == 0 ? source : $"{string.Join(" · ", parts)} ({source})";
        }
    }
}
