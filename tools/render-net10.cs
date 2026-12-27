#:property TargetFramework=net10.0
#:property PublishAot=false
#:project ../Net.Code.Pdf.Templating/Net.Code.Pdf.Templating.csproj

// Renders a template with the library's .NET 10 build, on the .NET 10 runtime, for tools/ci-extra.sh: the tests and the
// CLI use the .NET 11 build. Usage, from the repository root:
//
//   dotnet run tools/render-net10.cs -- <template> <JSON array of one record> <output.pdf>

using System.Text.Json;
using Net.Code.Pdf.Templating;

if (Environment.Version.Major != 10)
{
    Console.Error.WriteLine($"This runs on .NET {Environment.Version}, not on .NET 10.");
    return 1;
}

// The asset root is the repository, as the CLI is given it: the examples share fonts and brands.
var options = new TemplateOptions { Assets = new DirectoryAssetProvider(".", Path.GetDirectoryName(args[0])!) };
var template = DocumentTemplate.Load(args[0], options);
using var data = JsonDocument.Parse(File.ReadAllText(args[1]));
File.WriteAllBytes(args[2], template.Render(data.RootElement[0]));
return 0;
