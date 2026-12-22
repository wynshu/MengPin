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
            string installDir = parent?.FullName ?? dataDir;
            string installCfg = Path.Combine(installDir, "config");
            if (IsDirWritable(installCfg))
            {
                MigrateConfig(installCfg, new[]
                {
                    Path.Combine(installDir, "1.0.0", "config"),
                    dataDir,
                });
                return installCfg;
            }

            // 安装到 Program Files 等只读目录：个人配置放到当前用户的 LocalAppData。
            string local = Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? "";
            if (string.IsNullOrEmpty(local)) return installCfg;
            string perUser = Path.Combine(local, "MengPin", "config");
            Directory.CreateDirectory(perUser);
            MigrateConfig(perUser, new[]
            {
                installCfg,
                Path.Combine(local, "Programs", "MengPin", "config"),
            });
            return perUser;
        }
        catch { }
        return dataDir;
    }

    private static bool IsDirWritable(string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            string probe = Path.Combine(dir, ".write_test_" + Guid.NewGuid().ToString("N"));
            File.WriteAllText(probe, "1");
            File.Delete(probe);
            return true;
        }
        catch { return false; }
    }

    private static void MigrateConfig(string targetDir, IEnumerable<string> sources)
    {
        foreach (string name in new[] { "settings.tsv", "user_dict.tsv" })
        {
            string target = Path.Combine(targetDir, name);
            if (File.Exists(target)) continue;
            foreach (string src in sources)
            {
                string sp = Path.Combine(src, name);
                if (File.Exists(sp)) { File.Copy(sp, target, false); break; }
            }
        }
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
