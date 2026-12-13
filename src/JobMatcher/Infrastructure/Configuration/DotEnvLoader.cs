namespace JobMatcher.Infrastructure.Configuration;

public static class DotEnvLoader
{
    public static void LoadIfExists(string rootPath)
    {
        string envPath = Path.Combine(rootPath, ".env");
        if (!File.Exists(envPath))
        {
            return;
        }

        HashSet<string> keysLoadedFromDotEnv = new(StringComparer.Ordinal);

        foreach (string line in File.ReadLines(envPath))
        {
            string trimmedLine = line.Trim();

            if (string.IsNullOrWhiteSpace(trimmedLine) || trimmedLine.StartsWith("#", StringComparison.Ordinal))
            {
                continue;
            }

            int separatorIndex = trimmedLine.IndexOf('=');
            if (separatorIndex <= 0)
            {
                continue;
            }

            string key = trimmedLine[..separatorIndex].Trim();
            if (string.IsNullOrWhiteSpace(key))
            {
                continue;
            }

            bool hasExistingEnvironmentValue = Environment.GetEnvironmentVariable(key) is not null;
            if (hasExistingEnvironmentValue && !keysLoadedFromDotEnv.Contains(key))
            {
                continue;
            }

            string value = trimmedLine[(separatorIndex + 1)..].Trim();
            value = TrimQuotes(value);
            Environment.SetEnvironmentVariable(key, value);
            keysLoadedFromDotEnv.Add(key);
        }
    }

    private static string TrimQuotes(string value)
    {
        if (value.Length >= 2)
        {
            bool hasDoubleQuotes = value.StartsWith('"') && value.EndsWith('"');
            bool hasSingleQuotes = value.StartsWith('\'') && value.EndsWith('\'');

            if (hasDoubleQuotes || hasSingleQuotes)
            {
                return value[1..^1];
            }
        }

        return value;
    }
}
