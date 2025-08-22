using System.Text.RegularExpressions;
using Microsoft.VisualBasic;

var slnPath = "/path/to/solution.sln";
(string label, string value)[] platforms =
[
    ("Windows", "x64")
];
string[] configs = ["DEBUG", "RELEASE", "PROFILE", "RETAIL"];

var baseDir = Path.GetDirectoryName(slnPath)! + "/";
var slnRegex = @"Project\(\""\{.+?\}\""\)\s*?=\s*?\"".+?\"",\s*?\""(?<projectPath>.+?)\""";
var slnText = File.ReadAllText(slnPath);
var projectPaths = new List<string>();
var padding = "                ";

foreach (Match match in Regex.Matches(slnText, slnRegex))
{
    var projectPath = Path.Combine(baseDir, match.Groups["projectPath"].ToString());
    if (!File.Exists(projectPath)) // its a solution folder
        continue;

    projectPaths.Add(projectPath);
}


var cppPropsText = """
{
    "configurations": [

""";

foreach (var platform in platforms)
{
    foreach (var config in configs)
    {
        var includes = new HashSet<string>();
        var defines = new HashSet<string>();

        foreach (var projectPath in projectPaths)
        {
            var projectParser = new ProjectParser(baseDir, projectPath, platform.value, config);
            projectParser.Parse();
            foreach (var include in projectParser.Includes)
            {
                includes.Add(include);
            }
            foreach (var define in projectParser.Defines)
            {
                defines.Add(define);
            }
        }

        cppPropsText += $$"""
                {
                    "name": "{{platform.label}} ({{config}})",
                    "includePath": [

        """;
        var soritedIncludes = includes.ToList();
        soritedIncludes.Sort();
        cppPropsText += $"{padding}\"" + string.Join($"\",\n{padding}\"", soritedIncludes) + "\"\n";
        cppPropsText += $$"""
                    ],
                    "defines": [

        """;
        cppPropsText += $"{padding}\"" + string.Join($"\",\n{padding}\"", defines) + "\"\n";
        cppPropsText += $$"""
                    ],
                    "windowsSdkVersion": "10.0.22621.0",
                    "compilerPath": "cl.exe",
                    "cppStandard": "c++17",
                    "intelliSenseMode": "windows-msvc-x64"
                },
        """;
    }
}

cppPropsText = cppPropsText.Remove(cppPropsText.Length - 1);
cppPropsText += """

    ],
    "version": 4
}
""";

File.WriteAllText("cppprops.json", cppPropsText);