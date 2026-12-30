using SimpleBehav.SpecGen;

namespace SimpleBehav.Tests;

public class PatchCoverageTests
{
    private const string Cobertura = """
        <?xml version="1.0" encoding="utf-8"?>
        <coverage line-rate="0.5" version="1.9">
          <sources>
            <source>/repo</source>
          </sources>
          <packages>
            <package name="App">
              <classes>
                <class name="App.Calc" filename="src/Calc.cs">
                  <lines>
                    <line number="10" hits="3" />
                    <line number="11" hits="0" />
                    <line number="12" hits="1" />
                  </lines>
                </class>
              </classes>
            </package>
          </packages>
        </coverage>
        """;

    private const string Lcov = """
        TN:
        SF:src/Calc.cs
        DA:10,1
        DA:11,0
        DA:13,4
        LF:3
        LH:2
        end_of_record
        """;

    [Test]
    public void Cobertura_ReadsLineHits_AndResolvesRelativeFilenames()
    {
        var index = CoberturaParser.Parse(Cobertura);

        Assert.That(index.Hits("src/Calc.cs", 10), Is.EqualTo(3));
        Assert.That(index.Hits("src/Calc.cs", 11), Is.EqualTo(0));
        Assert.That(index.Hits("src/Calc.cs", 99), Is.Null);
    }

    [Test]
    public void Jacoco_ReadsKotlinLineHits()
    {
        const string jacoco = """
            <?xml version="1.0"?>
            <report name="kover">
              <package name="simplebehav">
                <sourcefile name="Spec.kt">
                  <line nr="10" mi="0" ci="4"/>
                  <line nr="11" mi="3" ci="0"/>
                </sourcefile>
              </package>
            </report>
            """;

        var index = JacocoParser.Parse(jacoco);

        Assert.That(index.Hits("simplebehav/Spec.kt", 10), Is.EqualTo(4));
        Assert.That(index.Hits("DSL/kotlin/src/main/kotlin/simplebehav/Spec.kt", 11), Is.EqualTo(0));

        var dir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "report.xml"), jacoco);
            var loaded = CoverageLoader.Load(dir);
            Assert.That(loaded.Hits("simplebehav/Spec.kt", 10), Is.EqualTo(4));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Test]
    public void Lcov_ReadsDaRecords()
    {
        var index = LcovParser.Parse(Lcov);

        Assert.That(index.Hits("src/Calc.cs", 10), Is.EqualTo(1));
        Assert.That(index.Hits("src/Calc.cs", 11), Is.EqualTo(0));
        Assert.That(index.Hits("src/Calc.cs", 13), Is.EqualTo(4));
    }

    [Test]
    public void Loader_MergesCoberturaAndLcov_TakingTheHigherHitCount()
    {
        var root = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        Directory.CreateDirectory(root);
        try
        {
            File.WriteAllText(Path.Combine(root, "coverage.cobertura.xml"), Cobertura);
            File.WriteAllText(Path.Combine(root, "dsl-lcov.info"), Lcov);

            var index = CoverageLoader.Load(root);

            Assert.That(index.Hits("src/Calc.cs", 10), Is.EqualTo(3));
            Assert.That(index.Hits("src/Calc.cs", 11), Is.EqualTo(0));
            Assert.That(index.Hits("src/Calc.cs", 13), Is.EqualTo(4));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Test]
    public void UnifiedDiff_CollectsAddedLinesOnTheNewSide()
    {
        const string diff = """
            diff --git a/src/Calc.cs b/src/Calc.cs
            index 1111111..2222222 100644
            --- a/src/Calc.cs
            +++ b/src/Calc.cs
            @@ -10,0 +11,2 @@
            +int x = 1;
            +int y = 2;
            @@ -20 +22 @@
            -old
            +changed
            diff --git a/gone.cs b/gone.cs
            deleted file mode 100644
            --- a/gone.cs
            +++ /dev/null
            @@ -1 +0,0 @@
            -removed
            """;

        var files = UnifiedDiff.Parse(diff);

        Assert.That(files, Has.Count.EqualTo(1));
        Assert.That(files[0].Path, Is.EqualTo("src/Calc.cs"));
        Assert.That(files[0].Lines, Is.EqualTo(new[] { 11, 12, 22 }));
    }

    [Test]
    public void UnifiedDiff_UnquotesPathsWithSpaces()
    {
        const string diff = """
            diff --git "a/src/My File.cs" "b/src/My File.cs"
            --- "a/src/My File.cs"
            +++ "b/src/My File.cs"
            @@ -0,0 +1 @@
            +class C {}
            """;

        var files = UnifiedDiff.Parse(diff);

        Assert.That(files.Single().Path, Is.EqualTo("src/My File.cs"));
        Assert.That(files.Single().Lines, Is.EqualTo(new[] { 1 }));
    }

    [Test]
    public void UnifiedDiff_TreatsPlusPlusPlusInsideAHunkAsAnAddedLine()
    {
        const string diff = """
            diff --git a/src/Calc.cs b/src/Calc.cs
            --- a/src/Calc.cs
            +++ b/src/Calc.cs
            @@ -4,0 +5 @@
            +++ counter
            @@ -8,0 +10 @@
            +int y = 2;
            """;

        var files = UnifiedDiff.Parse(diff);

        Assert.That(files, Has.Count.EqualTo(1));
        Assert.That(files[0].Path, Is.EqualTo("src/Calc.cs"));
        Assert.That(files[0].Lines, Is.EqualTo(new[] { 5, 10 }));
    }

    [Test]
    public void Compute_ScoresOnlyInstrumentableChangedLines()
    {
        var coverage = CoberturaParser.Parse(Cobertura);
        var report = PatchCoverage.Compute(
            "origin/main",
            "aaa",
            "bbb",
            [new ChangedFile("src/Calc.cs", [10, 11, 12, 40])],
            coverage);

        Assert.That(report.Summary.Covered, Is.EqualTo(2));
        Assert.That(report.Summary.Uncovered, Is.EqualTo(1));
        Assert.That(report.Summary.NotInstrumented, Is.EqualTo(1));
        Assert.That(report.Summary.Percent, Is.EqualTo(66.67));
        Assert.That(PatchCoverage.OverallStatus(report), Is.EqualTo(PatchStatus.Partial));
        Assert.That(report.Files.Single().Lines.Select(l => l.Status),
            Is.EqualTo(new[] { PatchStatus.Covered, PatchStatus.Uncovered, PatchStatus.Covered, PatchStatus.NotInstrumented }));
        Assert.That(report.Files.Single().Language, Is.EqualTo("csharp"));
        Assert.That(report.Languages.Single().Language, Is.EqualTo("csharp"));
    }

    [Test]
    public void Compute_ReportsPatchStatusPerLanguage()
    {
        var coverage = new CoverageIndex();
        coverage.Add("DSL/dotnet/SimpleBehav/Spec.cs", 4, 1);
        coverage.Add("simplebehav/Spec.kt", 8, 0);
        coverage.Add("DSL/typescript/src/index.ts", 2, 3);

        var report = PatchCoverage.Compute(
            "origin/main",
            "aaa",
            "bbb",
            [
                new ChangedFile("DSL/dotnet/SimpleBehav/Spec.cs", [4]),
                new ChangedFile("DSL/kotlin/src/main/kotlin/simplebehav/Spec.kt", [8]),
                new ChangedFile("DSL/typescript/src/index.ts", [2]),
            ],
            coverage);

        Assert.That(report.Languages.Select(l => (l.Language, l.Status, l.Percent)), Is.EqualTo(new[]
        {
            ("csharp", PatchStatus.Covered, 100.0),
            ("kotlin", PatchStatus.Uncovered, 0.0),
            ("typescript", PatchStatus.Covered, 100.0),
        }));
        Assert.That(PatchCoverage.FormatStatus(report), Does.Contain("kotlin 0% (uncovered)"));
        Assert.That(report.DslLanguages.Select(l => l.Language), Is.EqualTo(new[] { "csharp", "kotlin", "typescript" }));
        Assert.That(PatchCoverage.BelowFailUnder(report, 100), Is.True);
        Assert.That(PatchCoverage.FailUnderMessage(report, 100), Does.Contain("dsl kotlin 0%"));
    }

    [Test]
    public void Compute_KeepsToolingOutOfTheDslLanguageGate()
    {
        var coverage = new CoverageIndex();
        coverage.Add("LivingDoc/dotnet/SimpleBehav.SpecGen/Program.cs", 4, 0);

        var report = PatchCoverage.Compute(
            "origin/main",
            "aaa",
            "bbb",
            [new ChangedFile("LivingDoc/dotnet/SimpleBehav.SpecGen/Program.cs", [4])],
            coverage);

        Assert.That(report.Files.Single().Surface, Is.EqualTo("tooling"));
        Assert.That(report.DslLanguages, Is.Empty);
        Assert.That(PatchCoverage.BelowFailUnder(report, 100), Is.True);
        Assert.That(PatchCoverage.FailUnderMessage(report, 100), Does.Contain("overall 0%"));
        Assert.That(PatchCoverage.FailUnderMessage(report, 100), Does.Not.Contain("dsl "));
    }

    [Test]
    public void Hits_MatchCoveragePathsBySuffix()
    {
        var index = new CoverageIndex();
        index.Add("/home/ci/repo/src/Calc.cs", 4, 2);

        Assert.That(index.Hits("src/Calc.cs", 4), Is.EqualTo(2));
    }

    [Test]
    public async Task Analyze_ChecksWorkingTreeDiffAgainstDefaultBranch()
    {
        var root = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        var cobertura = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".cobertura.xml");
        Directory.CreateDirectory(root);
        try
        {
            Git(root, "init", "-b", "main");
            Git(root, "config", "user.email", "dev@example.com");
            Git(root, "config", "user.name", "Dev");
            Directory.CreateDirectory(Path.Combine(root, "src"));
            await File.WriteAllTextAsync(Path.Combine(root, "src", "Calc.cs"), "one\ntwo\nthree\n");
            Git(root, "add", "src/Calc.cs");
            Git(root, "commit", "-m", "baseline");
            Git(root, "checkout", "-b", "feature");
            await File.WriteAllTextAsync(Path.Combine(root, "src", "Calc.cs"), "one\ntwo changed\nthree\nfour\n");
            await File.WriteAllTextAsync(Path.Combine(root, "src", "New.cs"), "fresh\n");

            await File.WriteAllTextAsync(cobertura, """
                <?xml version="1.0"?>
                <coverage>
                  <packages><package name="App"><classes>
                    <class name="Calc" filename="src/Calc.cs">
                      <lines>
                        <line number="2" hits="1" />
                        <line number="4" hits="0" />
                      </lines>
                    </class>
                    <class name="New" filename="src/New.cs">
                      <lines>
                        <line number="1" hits="5" />
                      </lines>
                    </class>
                  </classes></package></packages>
                </coverage>
                """);

            var report = PatchCoverage.Analyze(root, cobertura, "main");
            var outDir = Path.Combine(root, "out");
            await PatchCoverageEmitter.EmitAsync(report, outDir);

            Assert.That(report.Base, Is.EqualTo("main"));
            Assert.That(report.Summary.Covered, Is.EqualTo(2));
            Assert.That(report.Summary.Uncovered, Is.EqualTo(1));
            Assert.That(report.Files.Select(f => f.Path), Is.EquivalentTo(new[] { "src/Calc.cs", "src/New.cs" }));
            Assert.That(PatchCoverage.FormatStatus(report), Does.Contain("partial").And.Contain("vs main"));

            var json = await File.ReadAllTextAsync(Path.Combine(outDir, "patch-coverage.json"));
            Assert.That(json, Does.Contain("\"percent\": 66.67").And.Contain("src/Calc.cs"));
            var html = await File.ReadAllTextAsync(Path.Combine(outDir, "index.html"));
            Assert.That(html, Does.Contain("Patch coverage").And.Contain("uncovered").And.Contain("two changed"));

            var cliOut = Path.Combine(root, "cli-out");
            var cli = RunCli("--patch-coverage", "--coverage", cobertura, "--out", cliOut, "--base", "main", "--repo", root);
            Assert.That(cli.ExitCode, Is.EqualTo(0), cli.Error);
            Assert.That(cli.Output, Does.Contain("Patch coverage").And.Contain("partial"));
            Assert.That(File.Exists(Path.Combine(cliOut, "patch-coverage.json")));

            var gated = RunCli("--patch-coverage", "--coverage", cobertura, "--out", cliOut, "--base", "main", "--repo", root, "--fail-under", "100");
            Assert.That(gated.ExitCode, Is.EqualTo(4), gated.Error);
            Assert.That(gated.Error, Does.Contain("below --fail-under"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
            if (File.Exists(cobertura)) File.Delete(cobertura);
        }
    }

    private static void Git(string cwd, params string[] args)
    {
        var start = new System.Diagnostics.ProcessStartInfo
        {
            FileName = "git",
            WorkingDirectory = cwd,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var arg in args) start.ArgumentList.Add(arg);
        using var process = System.Diagnostics.Process.Start(start)!;
        process.WaitForExit();
        Assert.That(process.ExitCode, Is.EqualTo(0), process.StandardError.ReadToEnd());
    }

    private static (int ExitCode, string Output, string Error) RunCli(params string[] args)
    {
        var start = new System.Diagnostics.ProcessStartInfo
        {
            FileName = "dotnet",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.ArgumentList.Add(Path.Combine(TestContext.CurrentContext.TestDirectory, "SimpleBehav.SpecGen.dll"));
        foreach (var arg in args) start.ArgumentList.Add(arg);
        using var process = System.Diagnostics.Process.Start(start)!;
        var output = process.StandardOutput.ReadToEnd();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, output, error);
    }
}
