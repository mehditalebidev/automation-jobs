using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using JobMatcher.Domain.Contracts;
using JobMatcher.Domain.Models;

namespace JobMatcher.Infrastructure.Ai;

public sealed class OpencodeCliAiMatcher : IAiMatcher
{
    private readonly string _command;
    private readonly string _model;
    private readonly SemaphoreSlim _sessionLock = new(1, 1);
    private string? _sessionId;
    private string? _profileHash;

    public OpencodeCliAiMatcher(string command, string model)
    {
        if (string.IsNullOrWhiteSpace(command))
        {
            throw new ArgumentException("OpenCode command is required.", nameof(command));
        }

        if (string.IsNullOrWhiteSpace(model))
        {
            throw new ArgumentException("OpenCode model is required.", nameof(model));
        }

        _command = command;
        _model = model;
    }

    public async Task<MatchResult> MatchAsync(JobPosting jobPosting, CandidateProfile candidateProfile, CancellationToken cancellationToken)
    {
        await EnsureSessionInitializedAsync(candidateProfile, cancellationToken);

        string prompt = BuildPrompt(jobPosting);
        Console.WriteLine($"[AI:OpenCode] Preparing request for job '{jobPosting.SourceJobId}' using model '{_model}' in session '{_sessionId}'.");
        Console.WriteLine($"[AI:OpenCode] Job prompt size: {prompt.Length} characters.");

        OpencodeCommandResult commandResult = await RunCommandAsync(prompt, _sessionId, cancellationToken);

        Console.WriteLine($"[AI:OpenCode] Process finished with exit code {commandResult.ExitCode}.");
        if (!string.IsNullOrWhiteSpace(commandResult.StandardError))
        {
            Console.WriteLine("[AI:OpenCode] stderr output:");
            Console.WriteLine(TrimForLog(commandResult.StandardError));
        }

        _sessionId = OpencodeCliResponseParser.ExtractSessionId(commandResult.StandardOutput) ?? _sessionId;

        if (commandResult.ExitCode != 0)
        {
            throw new OpencodeCliAiMatcherException(
                $"OpenCode CLI exited with code {commandResult.ExitCode}. stderr: {TrimForLog(commandResult.StandardError)} stdout: {TrimForLog(commandResult.StandardOutput)}");
        }

        OpencodeCliMatchPayload payload = OpencodeCliResponseParser.Parse(commandResult.StandardOutput);
        Console.WriteLine($"[AI:OpenCode] Parsed result: score={payload.Score}, reason='{payload.Reason}'");
        return new MatchResult(jobPosting, payload.Score, payload.Reason);
    }

    private async Task EnsureSessionInitializedAsync(CandidateProfile candidateProfile, CancellationToken cancellationToken)
    {
        string profileHash = ComputeProfileHash(candidateProfile);
        if (_sessionId is not null && string.Equals(_profileHash, profileHash, StringComparison.Ordinal))
        {
            return;
        }

        await _sessionLock.WaitAsync(cancellationToken);
        try
        {
            if (_sessionId is not null && string.Equals(_profileHash, profileHash, StringComparison.Ordinal))
            {
                return;
            }

            Console.WriteLine("[AI:OpenCode] Initializing profile context for matcher session...");
            string primerPrompt = JobMatchPromptBuilder.BuildProfilePrimer(candidateProfile);
            OpencodeCommandResult primerResult = await RunCommandAsync(primerPrompt, sessionId: null, cancellationToken);

            if (primerResult.ExitCode != 0)
            {
                throw new OpencodeCliAiMatcherException(
                    $"OpenCode CLI profile initialization failed with code {primerResult.ExitCode}. stderr: {TrimForLog(primerResult.StandardError)} stdout: {TrimForLog(primerResult.StandardOutput)}");
            }

            string? extractedSessionId = OpencodeCliResponseParser.ExtractSessionId(primerResult.StandardOutput);
            if (string.IsNullOrWhiteSpace(extractedSessionId))
            {
                throw new OpencodeCliAiMatcherException("OpenCode CLI profile initialization succeeded but no session id was returned.");
            }

            _sessionId = extractedSessionId;
            _profileHash = profileHash;
            Console.WriteLine($"[AI:OpenCode] Profile context initialized in session '{_sessionId}'.");
        }
        finally
        {
            _sessionLock.Release();
        }
    }

    private async Task<OpencodeCommandResult> RunCommandAsync(string prompt, string? sessionId, CancellationToken cancellationToken)
    {
        ProcessStartInfo startInfo = new()
        {
            FileName = _command,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        startInfo.ArgumentList.Add("run");
        startInfo.ArgumentList.Add("--format");
        startInfo.ArgumentList.Add("json");
        startInfo.ArgumentList.Add("-m");
        startInfo.ArgumentList.Add(_model);
        if (!string.IsNullOrWhiteSpace(sessionId))
        {
            startInfo.ArgumentList.Add("--session");
            startInfo.ArgumentList.Add(sessionId);
        }

        startInfo.ArgumentList.Add(prompt);

        using Process process = new() { StartInfo = startInfo };

        try
        {
            if (!process.Start())
            {
                throw new OpencodeCliAiMatcherException("Failed to start OpenCode CLI process.");
            }
        }
        catch (Exception exception)
        {
            throw new OpencodeCliAiMatcherException(
                $"Failed to launch OpenCode CLI command '{_command}'. Ensure it is installed and in PATH.",
                exception);
        }

        using CancellationTokenSource timeoutSource = new(TimeSpan.FromSeconds(90));
        using CancellationTokenSource linkedSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutSource.Token);

        Task<string> stdoutTask = process.StandardOutput.ReadToEndAsync(linkedSource.Token);
        Task<string> stderrTask = process.StandardError.ReadToEndAsync(linkedSource.Token);

        try
        {
            await process.WaitForExitAsync(linkedSource.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            TryKillProcess(process);
            throw new OpencodeCliAiMatcherException("OpenCode CLI call timed out after 90 seconds.");
        }

        string stdout = await stdoutTask;
        string stderr = await stderrTask;
        return new OpencodeCommandResult(process.ExitCode, stdout, stderr);
    }

    private static void TryKillProcess(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch
        {
            // best-effort cleanup
        }
    }

    private static string BuildPrompt(JobPosting jobPosting)
    {
        return JobMatchPromptBuilder.BuildJobOnly(jobPosting);
    }

    private static string ComputeProfileHash(CandidateProfile candidateProfile)
    {
        StringBuilder builder = new();
        builder.Append(candidateProfile.FullName.Trim());
        builder.Append('|');
        builder.Append(candidateProfile.Summary.Trim());
        builder.Append('|');
        foreach (string skill in candidateProfile.Skills)
        {
            builder.Append(skill.Trim());
            builder.Append(';');
        }

        byte[] bytes = Encoding.UTF8.GetBytes(builder.ToString());
        byte[] hash = SHA256.HashData(bytes);
        return Convert.ToHexString(hash);
    }

    private static string TrimForLog(string value)
    {
        string trimmed = value.Trim();
        if (trimmed.Length <= 600)
        {
            return trimmed;
        }

        return trimmed[..600] + "...";
    }

    private sealed record OpencodeCommandResult(int ExitCode, string StandardOutput, string StandardError);
}
