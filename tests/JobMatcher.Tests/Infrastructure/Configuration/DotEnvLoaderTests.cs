using JobMatcher.Infrastructure.Configuration;

namespace JobMatcher.Tests.Infrastructure.Configuration;

public sealed class DotEnvLoaderTests
{
    [Fact]
    public void LoadIfExists_ShouldLoadSupportedKeyValueLines()
    {
        string directoryPath = CreateTemporaryDirectory();
        string keyPlain = $"JM_TEST_PLAIN_{Guid.NewGuid():N}";
        string keyQuoted = $"JM_TEST_QUOTED_{Guid.NewGuid():N}";
        string keySingleQuoted = $"JM_TEST_SINGLE_QUOTED_{Guid.NewGuid():N}";
        string keyWithEquals = $"JM_TEST_WITH_EQUALS_{Guid.NewGuid():N}";

        try
        {
            Environment.SetEnvironmentVariable(keyPlain, null);
            Environment.SetEnvironmentVariable(keyQuoted, null);
            Environment.SetEnvironmentVariable(keySingleQuoted, null);
            Environment.SetEnvironmentVariable(keyWithEquals, null);

            string envContent = string.Join(Environment.NewLine,
            [
                "# comment",
                string.Empty,
                "not-a-valid-line",
                $"{keyPlain}=value",
                $"{keyQuoted}=\"  value in quotes  \"",
                $"{keySingleQuoted}='single-quoted'",
                $"{keyWithEquals}=value=with=equals"
            ]);

            File.WriteAllText(Path.Combine(directoryPath, ".env"), envContent);

            DotEnvLoader.LoadIfExists(directoryPath);

            Assert.Equal("value", Environment.GetEnvironmentVariable(keyPlain));
            Assert.Equal("  value in quotes  ", Environment.GetEnvironmentVariable(keyQuoted));
            Assert.Equal("single-quoted", Environment.GetEnvironmentVariable(keySingleQuoted));
            Assert.Equal("value=with=equals", Environment.GetEnvironmentVariable(keyWithEquals));
        }
        finally
        {
            Environment.SetEnvironmentVariable(keyPlain, null);
            Environment.SetEnvironmentVariable(keyQuoted, null);
            Environment.SetEnvironmentVariable(keySingleQuoted, null);
            Environment.SetEnvironmentVariable(keyWithEquals, null);
            DeleteDirectory(directoryPath);
        }
    }

    [Fact]
    public void LoadIfExists_ShouldNotOverrideExistingEnvironmentVariables()
    {
        string directoryPath = CreateTemporaryDirectory();
        string key = $"JM_TEST_OVERRIDE_{Guid.NewGuid():N}";

        try
        {
            Environment.SetEnvironmentVariable(key, "already-set");
            File.WriteAllText(Path.Combine(directoryPath, ".env"), $"{key}=from-dot-env");

            DotEnvLoader.LoadIfExists(directoryPath);

            Assert.Equal("already-set", Environment.GetEnvironmentVariable(key));
        }
        finally
        {
            Environment.SetEnvironmentVariable(key, null);
            DeleteDirectory(directoryPath);
        }
    }

    [Fact]
    public void LoadIfExists_ShouldUseLastValue_WhenKeyAppearsMultipleTimesInDotEnv()
    {
        string directoryPath = CreateTemporaryDirectory();
        string key = $"JM_TEST_DUPLICATE_{Guid.NewGuid():N}";

        try
        {
            Environment.SetEnvironmentVariable(key, null);
            string envContent = string.Join(Environment.NewLine,
            [
                $"{key}=first",
                $" {key}=second"
            ]);
            File.WriteAllText(Path.Combine(directoryPath, ".env"), envContent);

            DotEnvLoader.LoadIfExists(directoryPath);

            Assert.Equal("second", Environment.GetEnvironmentVariable(key));
        }
        finally
        {
            Environment.SetEnvironmentVariable(key, null);
            DeleteDirectory(directoryPath);
        }
    }

    private static string CreateTemporaryDirectory()
    {
        string directoryPath = Path.Combine(Path.GetTempPath(), $"jobmatcher-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directoryPath);
        return directoryPath;
    }

    private static void DeleteDirectory(string directoryPath)
    {
        if (Directory.Exists(directoryPath))
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }
}
