using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Xunit;

namespace Lib.Test;

[Collection("Serial")]
public class BbCliE2ETests
{
    [Theory]
    [InlineData(false, "no")]
    [InlineData(true, "yes")]
    public void TestFilePathBuildsOnlySelectedTestAndItsDependencies(bool absolutePath, string typeCheck)
    {
        var bbDll = Path.Combine(FindRepoRoot(), "bb", "bin", "Debug", "net10.0", "bb.dll");
        var projectDir = Path.Combine(Path.GetTempPath(), "bbcore-test-file-e2e-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(projectDir, "spec"));
        try
        {
            File.WriteAllText(Path.Combine(projectDir, "package.json"),
                """{"name":"test-file-e2e","main":"index.ts","bobril":{"dependencies":"disabled"}}""");
            File.WriteAllText(Path.Combine(projectDir, "index.ts"), "export const value = 1;");
            File.WriteAllText(Path.Combine(projectDir, "spec", "helper.ts"),
                "export const value = 'selected-dependency-marker';");
            File.WriteAllText(Path.Combine(projectDir, "spec", "selected.spec.ts"),
                """
                import { value } from './helper';
                describe('selected-suite-marker', () => {
                    it('works', () => expect(value).toBe('selected-dependency-marker'));
                });
                """);
            // This import would fail the build if the unrelated test were compiled.
            File.WriteAllText(Path.Combine(projectDir, "spec", "other.spec.ts"),
                "import './missing-dependency'; describe('unrelated-suite-marker', () => {});");
            var testPath = absolutePath ? Path.Combine(projectDir, "spec", "selected.spec.ts") : "spec/selected.spec.ts";

            RunBb(bbDll, projectDir, "test", "--testFilePath", testPath,
                "--filter", "^selected-suite-marker works$", "--dir", "dist", "-t", typeCheck);

            var distDir = Path.Combine(projectDir, "dist");
            Assert.True(File.Exists(Path.Combine(distDir, "test.html")));
            var bundle = string.Join("\n", Directory.EnumerateFiles(distDir, "*.js", SearchOption.AllDirectories)
                .Select(File.ReadAllText));
            Assert.Contains("selected-suite-marker", bundle);
            Assert.Contains("selected-dependency-marker", bundle);
            Assert.DoesNotContain("unrelated-suite-marker", bundle);
        }
        finally
        {
            DeleteFixtureProject(projectDir);
        }
    }

    [Fact]
    public void BuildCommandsWorkForProjectUsingBobrilG11n()
    {
        var repoRoot = FindRepoRoot();
        var bbDll = Path.Combine(repoRoot, "bb", "bin", "Debug", "net10.0", "bb.dll");
        Assert.True(File.Exists(bbDll), $"bb executable not found at {bbDll}");

        var projectDir = PrepareFixtureProject(repoRoot);
        try
        {
            RunBb(bbDll, projectDir, "build", "-f", "1");
            AssertBuildOutput(projectDir);

            var distDir = Path.Combine(projectDir, "dist");
            if (Directory.Exists(distDir))
                Directory.Delete(distDir, true);

            RunBb(bbDll, projectDir, "build");
            AssertBuildOutput(projectDir);
        }
        finally
        {
            DeleteFixtureProject(projectDir);
        }
    }

    [Theory]
    [InlineData("throw new Error('compiler setup failed');", "compiler setup failed")]
    [InlineData("""
        var ts = {
            version: "6.0.2",
            getDefaultCompilerOptions() { return {}; },
            createProgram() { throw new Error("type check failed"); }
        };
        """, "type check failed")]
    public void BuildExitsWithErrorWhenCompilerThrows(string compiler, string expectedMessage)
    {
        var bbDll = Path.Combine(FindRepoRoot(), "bb", "bin", "Debug", "net10.0", "bb.dll");
        var projectDir = Directory.CreateTempSubdirectory("bbcore-compiler-failure-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(projectDir, "package.json"),
                """
                {"name":"compiler-failure","main":"index.ts","devDependencies":{"typescript":"6.0.2"},
                 "bobril":{"dependencies":"disabled"}}
                """);
            File.WriteAllText(Path.Combine(projectDir, "index.ts"), "export const value = 1;");
            var tsDir = Path.Combine(projectDir, "node_modules", "typescript");
            Directory.CreateDirectory(Path.Combine(tsDir, "lib"));
            File.WriteAllText(Path.Combine(tsDir, "package.json"), """{"name":"typescript","version":"6.0.2"}""");
            File.WriteAllText(Path.Combine(tsDir, "lib", "typescript.js"), compiler);

            var output = RunBb(bbDll, projectDir, 1, "build", "-t", "only");
            Assert.Contains(expectedMessage, output);
            Assert.Contains("Build done", output);
        }
        finally
        {
            DeleteFixtureProject(projectDir);
        }
    }

    static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "bb", "bb.csproj")))
                return dir.FullName;
            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate repository root.");
    }

    static string PrepareFixtureProject(string repoRoot)
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "bbcore-g11n-e2e-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        CopyDirectory(Path.Combine(repoRoot, "TestProjects", "G11nBuildE2E"), tempDir);
        var sourceNodeModulesDir = Path.Combine(repoRoot, "TestProjects", "BbApp", "node_modules");
        var tempNodeModulesDir = Path.Combine(tempDir, "node_modules");
        Directory.CreateDirectory(tempNodeModulesDir);
        Directory.CreateSymbolicLink(
            Path.Combine(tempNodeModulesDir, "bobril"),
            Path.Combine(sourceNodeModulesDir, "bobril"));
        Directory.CreateSymbolicLink(
            Path.Combine(tempNodeModulesDir, "moment"),
            Path.Combine(sourceNodeModulesDir, "moment"));
        CopyDirectory(
            Path.Combine(sourceNodeModulesDir, "bobril-g11n"),
            Path.Combine(tempNodeModulesDir, "bobril-g11n"));
        var formatterPath = Path.Combine(tempNodeModulesDir, "bobril-g11n", "src", "msgFormatter.ts");
        var formatterContent = File.ReadAllText(formatterPath);
        formatterContent = formatterContent.Replace(
            "import * as moment from \"moment\";",
            "import moment from \"moment\";",
            StringComparison.Ordinal);
        File.WriteAllText(formatterPath, formatterContent);

        return tempDir;
    }

    static void AssertBuildOutput(string projectDir)
    {
        var distDir = Path.Combine(projectDir, "dist");
        Assert.True(Directory.Exists(distDir), "dist directory was not created.");
        Assert.True(Directory.EnumerateFiles(distDir, "*.js", SearchOption.TopDirectoryOnly).Any(),
            "No JavaScript bundle was produced.");
        Assert.True(File.Exists(Path.Combine(distDir, "index.html")), "index.html was not produced.");
    }

    static void DeleteFixtureProject(string projectDir)
    {
        if (Directory.Exists(projectDir))
            Directory.Delete(projectDir, true);
    }

    static void RunBb(string bbDll, string workingDirectory, params string[] arguments)
    {
        RunBb(bbDll, workingDirectory, 0, arguments);
    }

    static string RunBb(string bbDll, string workingDirectory, int expectedExitCode, params string[] arguments)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "dotnet",
                WorkingDirectory = workingDirectory,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            }
        };
        process.StartInfo.ArgumentList.Add(bbDll);
        foreach (var argument in arguments)
            process.StartInfo.ArgumentList.Add(argument);

        process.Start();
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        var exited = process.WaitForExit(TimeSpan.FromMinutes(2));
        if (!exited)
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit();
        }

        var output = stdout.GetAwaiter().GetResult() + stderr.GetAwaiter().GetResult();
        var command = $"dotnet {bbDll} {string.Join(" ", arguments)}";
        Assert.True(exited, $"Command timed out: {command}{Environment.NewLine}{output}");
        Assert.True(process.ExitCode == expectedExitCode,
            $"Expected exit code {expectedExitCode}, got {process.ExitCode}: {command}{Environment.NewLine}{output}");
        return output;
    }

    static void CopyDirectory(string sourceDir, string destinationDir)
    {
        Directory.CreateDirectory(destinationDir);
        foreach (var directory in Directory.GetDirectories(sourceDir, "*", SearchOption.AllDirectories))
        {
            Directory.CreateDirectory(directory.Replace(sourceDir, destinationDir, StringComparison.Ordinal));
        }

        foreach (var file in Directory.GetFiles(sourceDir, "*", SearchOption.AllDirectories))
        {
            File.Copy(file, file.Replace(sourceDir, destinationDir, StringComparison.Ordinal), true);
        }
    }
}
