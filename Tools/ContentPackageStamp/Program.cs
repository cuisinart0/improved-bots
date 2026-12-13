using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;

namespace ContentPackageStamp;

/// <summary>
/// Stamps a Barotrauma content package the same way the game's workshop publish staging does:
/// normalize every .xml with <see cref="XDocument.Save(string)"/>, rewrite filelist.xml like
/// ModProject, and compute expectedhash like ContentPackage.CalculateHash.
/// </summary>
internal static class Program
{
    private const string DefaultAccentColor = "{R:147 G:112 B:219 A:255}";
    private const string DefaultGameVersion = "1.15.38.1";

    private static int Main(string[] args)
    {
        try
        {
            var options = Options.Parse(args);
            Stamp(options);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"error: {ex.Message}");
            return 1;
        }
    }

    private static void Stamp(Options options)
    {
        string modDir = Path.GetFullPath(options.ModDir);
        if (!Directory.Exists(modDir))
        {
            throw new DirectoryNotFoundException($"mod dir not found: {modDir}");
        }

        if (!options.SkipNormalize)
        {
            NormalizeAllXml(modDir);
        }

        string gameVersion = options.GameVersion
            ?? Environment.GetEnvironmentVariable("BAROTRAUMA_GAME_VERSION")
            ?? DefaultGameVersion;

        string expectedHash = StampFileList(
            modDir,
            options.ModVersion,
            gameVersion,
            options.SteamWorkshopId,
            options.AccentColor);

        Console.WriteLine($"Stamped {Path.Combine(modDir, "filelist.xml")}");
        Console.WriteLine($"  modversion={options.ModVersion}");
        Console.WriteLine($"  gameversion={gameVersion}");
        if (!string.IsNullOrEmpty(options.SteamWorkshopId))
        {
            Console.WriteLine($"  steamworkshopid={options.SteamWorkshopId}");
        }

        Console.WriteLine($"  expectedhash={expectedHash}");
    }

    private static void NormalizeAllXml(string modDir)
    {
        foreach (string path in Directory.EnumerateFiles(modDir, "*.xml", SearchOption.AllDirectories)
                     .OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
        {
            string relative = Path.GetRelativePath(modDir, path);
            if (relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                .Any(part => part.StartsWith(".", StringComparison.Ordinal)))
            {
                continue;
            }

            // Exact same API Barotrauma Workshop.CopyFile uses (via SaveSafe -> XDocument.Save).
            XDocument.Load(path).Save(path);
        }
    }

    private static string StampFileList(
        string modDir,
        string modVersion,
        string gameVersion,
        string? steamWorkshopId,
        string accentColor)
    {
        string fileListPath = Path.Combine(modDir, "filelist.xml");
        if (!File.Exists(fileListPath))
        {
            throw new FileNotFoundException($"Missing filelist.xml in {modDir}", fileListPath);
        }

        XDocument src = XDocument.Load(fileListPath);
        XElement srcRoot = src.Root ?? throw new InvalidOperationException("filelist.xml root is null");

        string name = ((string?)srcRoot.Attribute("name") ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(name))
        {
            throw new InvalidOperationException("filelist.xml is missing a non-empty name attribute");
        }

        var entries = CollectFileListEntries(srcRoot);
        if (entries.Count == 0)
        {
            throw new InvalidOperationException("filelist.xml contains no content file entries");
        }

        string expectedHash = CalculatePackageHash(modDir, entries, name, modVersion);

        // Match ModProject.ToXDocument shape (lowercase contentpackage + publish attrs).
        var root = new XElement(
            "contentpackage",
            new XAttribute("name", name),
            new XAttribute("modversion", modVersion),
            new XAttribute("corepackage", "False"));

        if (!string.IsNullOrEmpty(steamWorkshopId))
        {
            root.Add(new XAttribute("steamworkshopid", steamWorkshopId));
        }

        root.Add(
            new XAttribute("gameversion", gameVersion),
            new XAttribute("expectedhash", expectedHash),
            new XAttribute("AccentColor", accentColor));

        foreach ((string elementName, string fileAttr) in entries)
        {
            root.Add(new XElement(elementName, new XAttribute("file", fileAttr)));
        }

        new XDocument(root).Save(fileListPath);
        return expectedHash;
    }

    private static List<(string ElementName, string FileAttr)> CollectFileListEntries(XElement root)
    {
        var entries = new List<(string, string)>();
        foreach (XElement child in root.Elements())
        {
            string localName = child.Name.LocalName;
            if (localName is "Dependency" or "FileGroup")
            {
                continue;
            }

            string? fileAttr = (string?)child.Attribute("file");
            if (string.IsNullOrWhiteSpace(fileAttr))
            {
                continue;
            }

            entries.Add((localName, fileAttr.Replace('\\', '/')));
        }

        return entries;
    }

    /// <summary>Mirrors Barotrauma ContentPackage.CalculateHash.</summary>
    private static string CalculatePackageHash(
        string modDir,
        IReadOnlyList<(string ElementName, string FileAttr)> entries,
        string name,
        string modVersion)
    {
        using IncrementalHash incrementalHash = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
        foreach ((_, string fileAttr) in entries)
        {
            string path = ResolveModPath(modDir, fileAttr);
            if (!File.Exists(path))
            {
                throw new FileNotFoundException($"Content file listed in filelist.xml not found: {fileAttr}", path);
            }

            incrementalHash.AppendData(FileContentHash(path));
        }

        if (!string.IsNullOrEmpty(name))
        {
            incrementalHash.AppendData(Encoding.UTF8.GetBytes(name));
        }

        incrementalHash.AppendData(Encoding.UTF8.GetBytes(modVersion));
        return Convert.ToHexString(incrementalHash.GetHashAndReset());
    }

    /// <summary>Mirrors Barotrauma Md5Hash.CalculateForFile(..., IgnoreWhitespace).</summary>
    private static byte[] FileContentHash(string path)
    {
        string text = File.ReadAllText(path, Encoding.UTF8);
        string withoutWhitespace = RemoveWhitespace(text);
        return MD5.HashData(Encoding.UTF8.GetBytes(withoutWhitespace));
    }

    /// <summary>Mirrors Barotrauma Md5Hash.RemoveWhitespace.</summary>
    private static string RemoveWhitespace(string s)
    {
        var sb = new StringBuilder(s.Length / 2);
        foreach (char c in s)
        {
            if (char.IsWhiteSpace(c))
            {
                continue;
            }

            sb.Append(c);
        }

        return sb.ToString();
    }

    private static string ResolveModPath(string modDir, string fileAttr)
    {
        const string prefix = "%ModDir%/";
        string rel = fileAttr;
        if (rel.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            rel = rel[prefix.Length..];
        }

        return Path.Combine(modDir, rel.Replace('/', Path.DirectorySeparatorChar));
    }

    private sealed class Options
    {
        public required string ModDir { get; init; }
        public required string ModVersion { get; init; }
        public string? GameVersion { get; init; }
        public string? SteamWorkshopId { get; init; }
        public string AccentColor { get; init; } = DefaultAccentColor;
        public bool SkipNormalize { get; init; }

        public static Options Parse(string[] args)
        {
            if (args.Length == 0)
            {
                throw new ArgumentException(Usage);
            }

            string? modDir = null;
            string? modVersion = null;
            string? gameVersion = null;
            string? steamWorkshopId = null;
            string accentColor = DefaultAccentColor;
            bool skipNormalize = false;

            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                switch (arg)
                {
                    case "--mod-version":
                        modVersion = RequireValue(args, ref i, arg);
                        break;
                    case "--game-version":
                        gameVersion = RequireValue(args, ref i, arg);
                        break;
                    case "--steam-workshop-id":
                        steamWorkshopId = RequireValue(args, ref i, arg);
                        break;
                    case "--accent-color":
                        accentColor = RequireValue(args, ref i, arg);
                        break;
                    case "--skip-normalize":
                        skipNormalize = true;
                        break;
                    case "--help":
                    case "-h":
                        throw new ArgumentException(Usage);
                    default:
                        if (arg.StartsWith('-'))
                        {
                            throw new ArgumentException($"Unknown argument '{arg}'.\n{Usage}");
                        }

                        if (modDir != null)
                        {
                            throw new ArgumentException($"Unexpected argument '{arg}'.\n{Usage}");
                        }

                        modDir = arg;
                        break;
                }
            }

            if (string.IsNullOrWhiteSpace(modDir))
            {
                throw new ArgumentException($"Missing mod directory.\n{Usage}");
            }

            if (string.IsNullOrWhiteSpace(modVersion))
            {
                throw new ArgumentException($"Missing --mod-version.\n{Usage}");
            }

            return new Options
            {
                ModDir = modDir,
                ModVersion = modVersion,
                GameVersion = gameVersion,
                SteamWorkshopId = steamWorkshopId,
                AccentColor = accentColor,
                SkipNormalize = skipNormalize,
            };
        }

        private static string RequireValue(string[] args, ref int index, string name)
        {
            if (index + 1 >= args.Length)
            {
                throw new ArgumentException($"Missing value for {name}.\n{Usage}");
            }

            index++;
            return args[index];
        }

        private static string Usage =>
            """
            Usage: ContentPackageStamp <mod-dir> --mod-version <semver> [--game-version <ver>]
                                       [--steam-workshop-id <id>] [--accent-color <color>]
                                       [--skip-normalize]
            """;
    }
}
