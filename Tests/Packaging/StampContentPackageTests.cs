using System;
using System.Diagnostics;
using System.IO;
using System.Xml.Linq;
using FluentAssertions;
using Xunit;

namespace ImprovedBots.Tests.Packaging;

public sealed class StampContentPackageTests
{
    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Tools", "ContentPackageStamp", "ContentPackageStamp.csproj")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate repository root containing Tools/ContentPackageStamp.");
    }

    [Fact]
    public void StampContentPackage_UsesDotNetXmlSaveAndWritesExpectedHash()
    {
        string root = FindRepoRoot();
        string project = Path.Combine(root, "Tools", "ContentPackageStamp", "ContentPackageStamp.csproj");
        string sourceBuilder = Path.Combine(root, "ContentPackageBuilder");

        string tempRoot = Path.Combine(Path.GetTempPath(), "ImprovedBotsStampTests", Guid.NewGuid().ToString("N"));
        string modDir = Path.Combine(tempRoot, "ImprovedBots");
        Directory.CreateDirectory(modDir);

        try
        {
            File.Copy(Path.Combine(sourceBuilder, "filelist.xml"), Path.Combine(modDir, "filelist.xml"));
            File.Copy(Path.Combine(sourceBuilder, "PluginInfo.xml"), Path.Combine(modDir, "PluginInfo.xml"));
            CopyDirectory(Path.Combine(sourceBuilder, "Content"), Path.Combine(modDir, "Content"));

            foreach (string path in Directory.EnumerateFiles(modDir, "*.xml", SearchOption.AllDirectories))
            {
                string text = File.ReadAllText(path).Replace("%ModName%", "ImprovedBots", StringComparison.Ordinal);
                File.WriteAllText(path, text);
            }

            // Messy PluginInfo like a pre-client LocalMods / steamcmd upload (UTF-8 uppercase).
            File.WriteAllText(
                Path.Combine(modDir, "PluginInfo.xml"),
                """
                <?xml version="1.0" encoding="UTF-8" ?>
                <PluginInfos notsyncedinmultiplayer="false" >
                  <MainAssemblyInfo assemblypath="%ModDir%/Windows/Server/ImprovedBotsServer.dll" platforms="Windows" targets="Server" />
                  <MainAssemblyInfo assemblypath="%ModDir%/Windows/Client/ImprovedBotsClient.dll" platforms="Windows" targets="Client" />

                  <MainAssemblyInfo assemblypath="%ModDir%/Linux/Server/ImprovedBotsServer.dll" platforms="Linux" targets="Server" />
                  <MainAssemblyInfo assemblypath="%ModDir%/Linux/Client/ImprovedBotsClient.dll" platforms="Linux" targets="Client" />

                  <MainAssemblyInfo assemblypath="%ModDir%/Mac/Server/ImprovedBotsServer.dll" platforms="Mac" targets="Server" />
                  <MainAssemblyInfo assemblypath="%ModDir%/Mac/Client/ImprovedBotsClient.dll" platforms="Mac" targets="Client" />
                </PluginInfos>
                """);

            RunStamp(project, modDir, "--mod-version", "9.9.9", "--game-version", "1.15.38.1", "--steam-workshop-id", "3852045630");

            var fileList = XDocument.Load(Path.Combine(modDir, "filelist.xml"));
            fileList.Root!.Name.LocalName.Should().Be("contentpackage");
            fileList.Root.Attribute("name")!.Value.Should().Be("ImprovedBots");
            fileList.Root.Attribute("modversion")!.Value.Should().Be("9.9.9");
            fileList.Root.Attribute("gameversion")!.Value.Should().Be("1.15.38.1");
            fileList.Root.Attribute("steamworkshopid")!.Value.Should().Be("3852045630");
            fileList.Root.Attribute("expectedhash")!.Value.Should().MatchRegex("^[0-9A-F]{32}$");

            string pluginInfo = File.ReadAllText(Path.Combine(modDir, "PluginInfo.xml"));
            pluginInfo.Should().Contain("encoding=\"utf-8\"");
            pluginInfo.Should().NotContain("encoding=\"UTF-8\"");

            // A second XDocument.Save pass (what clients do on install) must not change the package hash.
            string firstHash = fileList.Root.Attribute("expectedhash")!.Value;
            foreach (string path in Directory.EnumerateFiles(modDir, "*.xml", SearchOption.AllDirectories))
            {
                XDocument.Load(path).Save(path);
            }

            RunStamp(project, modDir, "--mod-version", "9.9.9", "--game-version", "1.15.38.1", "--steam-workshop-id", "3852045630");
            var again = XDocument.Load(Path.Combine(modDir, "filelist.xml"));
            again.Root!.Attribute("expectedhash")!.Value.Should().Be(firstHash);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (string dir in Directory.EnumerateDirectories(source, "*", SearchOption.AllDirectories))
        {
            Directory.CreateDirectory(dir.Replace(source, destination));
        }

        foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            string dest = file.Replace(source, destination);
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(file, dest, overwrite: true);
        }
    }

    private static void RunStamp(string project, params string[] args)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "dotnet",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        psi.ArgumentList.Add("run");
        psi.ArgumentList.Add("--project");
        psi.ArgumentList.Add(project);
        psi.ArgumentList.Add("-c");
        psi.ArgumentList.Add("Release");
        psi.ArgumentList.Add("--");
        foreach (string arg in args)
        {
            psi.ArgumentList.Add(arg);
        }

        using var process = Process.Start(psi)!;
        string stdout = process.StandardOutput.ReadToEnd();
        string stderr = process.StandardError.ReadToEnd();
        process.WaitForExit(120_000).Should().BeTrue("ContentPackageStamp should finish within 120s");
        process.ExitCode.Should().Be(0, $"stdout:\n{stdout}\nstderr:\n{stderr}");
    }
}
