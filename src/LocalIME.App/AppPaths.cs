namespace LocalIME.App;

internal static class AppPaths
{
    public static string FindDataDir()
    {
        var candidates = new List<string>();
        string? env = Environment.GetEnvironmentVariable("LOCALIME_DATA");
        if (!string.IsNullOrEmpty(env)) candidates.Add(env);

        string baseDir = AppContext.BaseDirectory;
        candidates.Add(Path.Combine(baseDir, "data"));
        candidates.Add(Path.Combine(baseDir, "MengPin", "data"));
        candidates.Add(Path.Combine(baseDir, "LocalIME", "data"));
        var dir = new DirectoryInfo(baseDir);
        for (int i = 0; i < 7 && dir != null; i++, dir = dir.Parent)
            candidates.Add(Path.Combine(dir.FullName, "data"));

        foreach (var c in candidates)
        {
            try
            {
                string full = Path.GetFullPath(c);
                if (File.Exists(Path.Combine(full, "MengPin.dict.tsv")) || File.Exists(Path.Combine(full, "dict.tsv"))) return full;
            }
            catch { }
        }
        return Path.GetFullPath(Path.Combine(baseDir, "data"));
    }

    public static string FindDictionaryPath(string dataDir)
    {
        string integrated = Path.Combine(dataDir, "MengPin.dict.tsv");
        return File.Exists(integrated) ? integrated : Path.Combine(dataDir, "dict.tsv");
    }

    public static string FindConfigDir(string dataDir)
    {
        try
        {
            string? env = Environment.GetEnvironmentVariable("LOCALIME_CONFIG");
            if (!string.IsNullOrEmpty(env))
            {
                Directory.CreateDirectory(env);
                return Path.GetFullPath(env);
            }

            var parent = Directory.GetParent(dataDir);
            if (parent == null) return dataDir;
            string config = Path.Combine(parent.FullName, "config");
            Directory.CreateDirectory(config);
            foreach (string name in new[] { "settings.tsv", "user_dict.tsv" })
            {
                string target = Path.Combine(config, name);
                if (File.Exists(target)) continue;
                foreach (string source in new[]
                {
                    Path.Combine(parent.FullName, "1.0.0", "config", name),
                    Path.Combine(dataDir, name),
                })
                {
                    if (!File.Exists(source)) continue;
                    File.Copy(source, target, false);
                    break;
                }
            }
            return config;
        }
        catch { }
        return dataDir;
    }

    public static string FindComponentsDir()
    {
        string? env = Environment.GetEnvironmentVariable("LOCALIME_COMPONENTS");
        if (!string.IsNullOrEmpty(env) && Directory.Exists(env)) return Path.GetFullPath(env);
        string baseDir = AppContext.BaseDirectory;
        var dir = new DirectoryInfo(baseDir);
        for (int i = 0; i < 8 && dir != null; i++, dir = dir.Parent)
        {
            string candidate = Path.Combine(dir.FullName, "components");
            if (Directory.Exists(candidate)) return candidate;
        }
        return Path.Combine(baseDir, "components");
    }
}
