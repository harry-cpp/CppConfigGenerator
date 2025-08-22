using System.Text.RegularExpressions;
using System.Xml;

class ProjectParser
{
    private static readonly Regex RegexExists = new(@"exists\((?<filePath>.+)\)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private string _baseDir;
    private string _projectPath;
    private string _projectDir;
    private string _platform;
    private string _config;
    private XmlDocument _xmlDocument;

    private HashSet<string> _parsedPropFiles;

    public ProjectParser(string baseDir, string filePath, string platform, string configuration)
    {
        _baseDir = baseDir;
        _projectPath = filePath;
        _projectDir = Path.GetDirectoryName(filePath)! + "/";
        _platform = platform;
        _config = configuration;
        _xmlDocument = new XmlDocument();
        _xmlDocument.Load(filePath);
        _parsedPropFiles = [];

        Defines = [];
        Includes = [];
    }

    public List<string> Defines { get; }

    public List<string> Includes { get; }

    public void Parse()
    {
        Console.WriteLine($"Parsing: {_projectPath}");
        ParseNode(_xmlDocument);

        // TODO: We don't set these, they are set by some system files that I don't wanna figure out :D
        if(_platform == "x64")
        {
            Defines.Add("UNICODE");
            Defines.Add("_UNICODE");
        }
    }

    private string ResolveStringSymbols(string str)
    {
        // TODO: Actually store vcxproj properties
        return str
            .Trim()
            .Replace("$(Configuration)", _config, StringComparison.CurrentCultureIgnoreCase)
            .Replace("$(Platform)", _platform, StringComparison.CurrentCultureIgnoreCase)
            .Replace("$(EE_PLATFORM)", _platform, StringComparison.CurrentCultureIgnoreCase)
            .Replace("$(SolutionDir)", _baseDir, StringComparison.CurrentCultureIgnoreCase)
            .Replace("$(EE_COMPILER)", "C_MSC", StringComparison.CurrentCultureIgnoreCase);
    }

    private bool ResovleSimpleCondition(string condition)
    {
        var conditionSplit = condition.Split(new[] { "==", "!=" }, StringSplitOptions.None);
        for(int i = 0; i < conditionSplit.Length; i++)
        {
            conditionSplit[i] = ResolveStringSymbols(conditionSplit[i]);

            if(conditionSplit[i].Contains('$'))
            {
                Console.WriteLine($"[{_projectPath}] Condition: {condition}");
                return false;
            }
        }

        if(conditionSplit.Length == 1)
        {
            var conditionStr = conditionSplit[0];
            var inverse = conditionStr.StartsWith("!");
            while(inverse)
            {
                conditionStr = conditionStr[1..];
                inverse = conditionStr.StartsWith('!');
            }

            var funcExists = RegexExists.Match(conditionStr);
            if(funcExists != null)
            {
                var filePath = funcExists.Groups["filePath"].ToString().Trim('\'');
                return !inverse == File.Exists(filePath);
            }
        }
        else if(conditionSplit.Length == 2)
        {
            var inverse = condition.Contains("!=");
            var isEqual = conditionSplit[0].Equals(conditionSplit[1], StringComparison.CurrentCultureIgnoreCase);

            return !inverse == isEqual;
        }

        // TODO: Maybe true so just let it pass...
        return false;
    }

    private void ParseNode(XmlNode node)
    {
        if(node.Attributes != null)
        {
            foreach(XmlAttribute attr in node.Attributes)
            {
                if(attr.Name == "Condition")
                {
                    if(attr.Value.Contains("$(UserRootDir)")) // TODO: Probably not needed, but maybe has some include paths we want
                    {
                        return;
                    }

                    // TODO: Support advanced condition that contain and, or, (, ) characters
                    if(!ResovleSimpleCondition(attr.Value))
                    {
                        return;
                    }
                }
            }
        }

        if(node.Name == "AdditionalIncludeDirectories")
        {
            AddIncludePaths(node.InnerText);
        }
        else if(node.Name == "PreprocessorDefinitions")
        {
            AddDefines(node.InnerText);
        }
        else if(node.Name == "Import")
        {
            var propsPath = ResolveStringSymbols(node.Attributes!["Project"]!.Value);

            if(!propsPath.Contains("$(VCTargetsPath)"))
            {
                ParseProps(propsPath);
            }
        }
        else
        {
            foreach(XmlNode child in node.ChildNodes)
            {
                ParseNode(child);
            }
        }
    }

    private void ParseProps(string propsPath)
    {
        if(!_parsedPropFiles.Add(propsPath) || !File.Exists(propsPath))
        {
            Console.WriteLine($"Props file not found: {propsPath}");
            return;
        }

        _xmlDocument = new XmlDocument();
        _xmlDocument.Load(propsPath);

        ParseNode(_xmlDocument);
    }

    private void AddDefines(string defines)
    {
        foreach(var define in defines.Split(';'))
        {
            var resolvedDefine = ResolveStringSymbols(define);
            if(resolvedDefine.Contains('$'))
                continue;

            Defines.Add(resolvedDefine);
        }
    }

    private void AddIncludePaths(string includePaths)
    {
        foreach(var includePath in includePaths.Split(';'))
        {
            string include = ResolveStringSymbols(includePath);
            if(include.Equals("%(AdditionalIncludeDirectories)", StringComparison.CurrentCultureIgnoreCase))
            {
                continue;
            }

            if(!Path.IsPathRooted(include))
            {
                if(include.StartsWith("$"))
                {
                    // TODO: We need to resolve symbols for SDK install locations
                    continue;
                }

                include = Path.GetFullPath(Path.Combine(_projectDir, include));
            }

            if(!Directory.Exists(include))
            {
                continue;
            }

            include = include
                .Replace('\\', '/')
                .Replace("//", "/")
                .Replace(_baseDir, "${workspaceFolder}")
                .TrimEnd('/');
            Includes.Add(include + "/**");
        }
    }
}
