using Chirograph.Tests.Scaffolding;

namespace Chirograph.Tests;

/// <summary>
/// An <c>AsyncApiClient</c> item generates, with Corvus, a producer for each operation of an AsyncAPI document that sends and a consumer
/// for each that receives, and a public <c>Add&lt;ClientName&gt;()</c> extension that registers them over the <c>IMessageTransport</c>
/// of the application.
/// </summary>
[TargetFrameworks]
public class AsyncApiClientTests(string targetFramework) : LoggerTest<TestRecord>(TestRecord.Create())
{
    /// <summary>
    /// Build seam: the application registers the producers and consumers with <c>AddRocketsEvents()</c>, publishes with the producer and
    /// receives with the consumer, over Corvus's in-memory transport, from a JSON and from a YAML document.
    /// </summary>
    [Test]
    [Arguments(".json")]
    [Arguments(".yaml")]
    public async Task Should_Generate_Registered_Producers_And_Consumers(string extension)
    {
        using var project = new SdkTestProject(targetFramework);
        project
           .AddProject("app/app.csproj", project.CreateConsumer().Hosting(targetFramework).InMemoryTransport().AsyncApiClient($"events{extension}"))
           .AddFile($"app/events{extension}", extension == ".json" ? RocketsEvents.Document : RocketsEvents.YamlDocument)
           .AddFile("app/Program.cs", RocketsEvents.Program);

        await project.Build("app");
        var output = await project.Run("app");

        await project.VerifyResult(output);
    }

    /// <summary>
    /// Build seam: the registration, and the producers and consumers it registers, which Chirograph finds in the code Corvus wrote.
    /// </summary>
    [Test]
    public async Task Should_Write_The_Registration()
    {
        using var project = new SdkTestProject(targetFramework);
        project.AddProject("lib/lib.csproj", project.CreateConsumer("Library").AsyncApiClient("events.json")).AddFile("lib/events.json", RocketsEvents.Document);

        await project.Build("lib");
        var directory = Path.Combine(project.Directory, "lib", "obj", "Debug", targetFramework, "openapi", "RocketsEvents");

        await project.VerifyResult(
            new
            {
                Registration = await File.ReadAllTextAsync(Path.Combine(directory, "RocketsEventsServiceCollectionExtensions.g.cs")),
                Clients = await File.ReadAllTextAsync(Path.Combine(directory, "generated", "RocketsEventsClients.g.cs")),
                Files = Files(directory),
            }
        );
    }

    /// <summary>
    /// Build seam: <c>Mode</c> chooses what is generated, the producers alone or the producers and the consumers (the default), in any
    /// case. The result is the classes Corvus wrote, without its models.
    /// </summary>
    [Test]
    [Arguments("Producer")]
    [Arguments("both")]
    public async Task Should_Generate_What_The_Mode_Asks_For(string mode)
    {
        using var project = new SdkTestProject(targetFramework);
        project
           .AddProject(
                "lib/lib.csproj",
                project.CreateConsumer("Library").AsyncApiClient("events.json", metadata: new Dictionary<string, string?> { ["Mode"] = mode })
            )
           .AddFile("lib/events.json", RocketsEvents.Document);

        await project.Build("lib");

        await project.VerifyResult(
            Files(Path.Combine(project.Directory, "lib", "obj", "Debug", targetFramework, "openapi", "RocketsEvents")),
            mode
        );
    }

    /// <summary>
    /// Evaluation seam: an <c>AsyncApiClient</c> downloads Corvus's tool and references its AsyncAPI runtime, and no transport.
    /// </summary>
    [Test]
    public async Task Should_Add_The_Packages_The_Client_Needs()
    {
        using var project = new SdkTestProject(targetFramework);
        project.AddProject("lib/lib.csproj", project.CreateConsumer("Library").AsyncApiClient("events.json"));

        await project.VerifyResult(
            new
            {
                PackageDownload = project.EvaluatedItems("lib/lib.csproj", "PackageDownload"),
                // without the abstractions, which depend on the target framework: see the next test
                PackageReference = project
                                  .EvaluatedItems("lib/lib.csproj", "PackageReference")
                                  .Where(z => z.Key != Abstractions)
                                  .ToDictionary(z => z.Key, z => z.Value),
            }
        );
    }

    /// <summary>
    /// Evaluation seam: the registration is written against Microsoft.Extensions.DependencyInjection.Abstractions, which Chirograph adds
    /// only where nothing brings it: before .NET 11, whose base framework has it, and in a project without a Microsoft.Extensions package.
    /// </summary>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Should_Add_The_Abstractions_Where_Nothing_Brings_Them(bool hosting)
    {
        using var project = new SdkTestProject(targetFramework);
        var consumer = project.CreateConsumer("Library").AsyncApiClient("events.json");
        project.AddProject("lib/lib.csproj", hosting ? consumer.Hosting(targetFramework) : consumer);

        var added = project.EvaluatedItems("lib/lib.csproj", "PackageReference").ContainsKey(Abstractions);

        await added.Should().BeEqualTo(!hosting && targetFramework == "net10.0");
    }

    /// <summary>
    /// Build seam: a project has clients of both kinds, an <c>OpenApiClient</c> of each generator beside an <c>AsyncApiClient</c>, and
    /// Corvus's tool is downloaded once for its two commands.
    /// </summary>
    [Test]
    public async Task Should_Generate_Beside_OpenApi_Clients()
    {
        using var project = new SdkTestProject(targetFramework);
        project
           .AddProject(
                "lib/lib.csproj",
                project
                   .CreateConsumer("Library")
                   .OpenApiClient(Generator.Kiota, "rockets.json", "KiotaClient", new Dictionary<string, string?> { ["Namespace"] = "Throwaway.Http.Kiota" })
                   .OpenApiClient(Generator.Corvus, "rockets.json", "CorvusClient", new Dictionary<string, string?> { ["Namespace"] = "Throwaway.Http.Rockets" })
                   .AsyncApiClient("events.json")
            )
           .AddFile("lib/rockets.json", RocketsApi.Document)
           .AddFile("lib/events.json", RocketsEvents.Document);

        var build = await project.Build("lib");

        await project.VerifyResult(new { Generated = build.GeneratedClients(), PackageDownload = project.EvaluatedItems("lib/lib.csproj", "PackageDownload") });
    }

    /// <summary>
    /// <c>CHIRO100</c>, <c>CHIRO111</c> and <c>CHIRO112</c>: an <c>AsyncApiClient</c> with a generator that isn't Corvus, one that names
    /// a project, and one whose <c>Mode</c> isn't one Corvus has.
    /// </summary>
    [Test]
    [Arguments("Generator", "Kiota", "events.json")]
    [Arguments("Generator", "corvus", "events.json")]
    [Arguments("Mode", "Publisher", "events.json")]
    [Arguments("Project", null, "../server/server.csproj")]
    public async Task Should_Fail_When_A_Client_Is_Not_One_Corvus_Generates(string metadata, string? value, string include)
    {
        using var project = new SdkTestProject(targetFramework);
        project
           .AddProject(
                "lib/lib.csproj",
                project.CreateConsumer("Library").AsyncApiClient(include, metadata: value is null ? null : new Dictionary<string, string?> { [metadata] = value })
            )
           .AddFile("lib/events.json", RocketsEvents.Document)
           .AddProject("server/server.csproj", project.CreateProject("Library"));

        await project.VerifyResult(await project.BuildDiagnostics("lib"), $"{metadata}_{value ?? "none"}");
    }

    /// <summary><c>CHIRO108</c>: an <c>AsyncApiClient</c> and an <c>OpenApiClient</c> share a <c>ClientName</c>, and so a folder and a registration.</summary>
    [Test]
    public async Task Should_Fail_When_It_Has_The_Name_Of_An_OpenApiClient()
    {
        using var project = new SdkTestProject(targetFramework);
        project
           .AddProject(
                "lib/lib.csproj",
                project.CreateConsumer("Library").OpenApiClient(Generator.Kiota, "rockets.json", "Rockets").AsyncApiClient("events.json", "Rockets")
            )
           .AddFile("lib/rockets.json", RocketsApi.Document)
           .AddFile("lib/events.json", RocketsEvents.Document);

        await project.VerifyResult(await project.BuildDiagnostics("lib"));
    }

    /// <summary>
    /// <c>CHIRO110</c>: Corvus generated no producer and no consumer, so <c>AddRocketsEvents()</c> would register nothing. Here the
    /// document has no operations, which Corvus takes without an error.
    /// </summary>
    [Test]
    public async Task Should_Fail_When_Corvus_Generates_Nothing_To_Register()
    {
        using var project = new SdkTestProject(targetFramework);
        project
           .AddProject("lib/lib.csproj", project.CreateConsumer("Library").AsyncApiClient("events.json"))
           .AddFile("lib/events.json", """{ "asyncapi": "3.0.0", "info": { "title": "Nothing", "version": "1.0.0" } }""");

        await project.VerifyResult(await project.BuildDiagnostics("lib"));
    }

    /// <summary><c>CHIRO107</c>: Corvus can't read the document, and the build fails with what it wrote.</summary>
    [Test]
    public async Task Should_Fail_When_Corvus_Cannot_Read_The_Document()
    {
        using var project = new SdkTestProject(targetFramework);
        project.AddProject("lib/lib.csproj", project.CreateConsumer("Library").AsyncApiClient("events.json")).AddFile("lib/events.json", """{ "asyncapi": "9.0.0" }""");

        await project.VerifyResult(await project.BuildDiagnostics("lib"));
    }

    private const string Abstractions = "Microsoft.Extensions.DependencyInjection.Abstractions";

    // the C# files of a client outside Corvus's models, relative to its folder
    private static string[] Files(string directory) =>
    [
        .. Directory.EnumerateFiles(directory, "*.cs", SearchOption.AllDirectories)
                    .Select(z => Path.GetRelativePath(directory, z).Replace('\\', '/'))
                    .Where(z => !z.Contains("/Models/", StringComparison.Ordinal))
                    .Order(StringComparer.Ordinal),
    ];
}
