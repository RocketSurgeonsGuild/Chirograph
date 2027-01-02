using Chirograph.Tests.Scaffolding;

namespace Chirograph.Tests;

/// <summary>
/// What only a Corvus <c>OpenApiClient</c> does: Corvus names its client classes after the tags of the document, so Chirograph finds
/// them in the code it wrote and registers each one over a transport of the client's <c>HttpClient</c>.
/// </summary>
[TargetFrameworks]
public class CorvusTests(string targetFramework) : LoggerTest<TestRecord>(TestRecord.Create())
{
    // RocketsApi's document with a second operation, each under a tag of its own
    private static readonly string TaggedDocument = RocketsApi
                                                   .Document.Replace("\"operationId\": \"GetRocket\",", "\"operationId\": \"GetRocket\", \"tags\": [\"Rockets\"],", StringComparison.Ordinal)
                                                   .Replace(
                                                        "\"paths\": {",
                                                        """
                                                        "paths": {
                                                            "/launches": {
                                                              "get": {
                                                                "operationId": "ListLaunches",
                                                                "tags": ["Launch Pads"],
                                                                "responses": { "204": { "description": "No launches." } }
                                                              }
                                                            },
                                                        """,
                                                        StringComparison.Ordinal
                                                    );

    /// <summary>
    /// Build seam: a document with two tags gives two client classes, and the registration registers both, each as its interface, over
    /// the one transport of the client.
    /// </summary>
    [Test]
    public async Task Should_Register_A_Client_For_Each_Tag()
    {
        using var project = new SdkTestProject(targetFramework);
        project.AddProject("lib/lib.csproj", project.CreateConsumer("Library").OpenApiClient(Generator.Corvus, "rockets.json")).AddFile("lib/rockets.json", TaggedDocument);

        await project.Build("lib");
        var generated = Path.Combine(project.Directory, "lib", "obj", "Debug", targetFramework, "openapi", "RocketsClient", "generated");

        await project.VerifyResult(
            new
            {
                Clients = await File.ReadAllTextAsync(Path.Combine(generated, "RocketsClientClients.g.cs")),
                // what Corvus wrote beside its models and the types of each operation: the client classes, and no lock file
                Files = Directory.EnumerateFiles(generated).Select(Path.GetFileName).Where(z => z!.Contains("Client", StringComparison.Ordinal) || !z.EndsWith(".cs", StringComparison.Ordinal)).Order(StringComparer.Ordinal),
            }
        );
    }

    /// <summary>
    /// Build seam: the client authenticates with the <c>IHttpAuthenticationProvider</c> of the container, keyed with the name of the
    /// client or unkeyed, and <c>ConfigureTransport</c> on the options wraps the transport the requests go through.
    /// </summary>
    [Test]
    [Arguments("Keyed")]
    [Arguments("Unkeyed")]
    [Arguments("ConfigureTransport")]
    public async Task Should_Use_The_Authentication_And_The_Transport_Of_The_Application(string variant)
    {
        await using var api = RocketsApi.Start();
        using var project = new SdkTestProject(targetFramework);
        var registration = variant switch
        {
            "Keyed" => """builder.Services.AddKeyedSingleton<IHttpAuthenticationProvider>("RocketsClient", new BearerTokenAuthenticationProvider("keyed-token")).AddRocketsClient();""",
            "Unkeyed" => """builder.Services.AddSingleton<IHttpAuthenticationProvider>(new BearerTokenAuthenticationProvider("unkeyed-token")).AddRocketsClient();""",
            _ => """builder.Services.AddRocketsClient(options => options.ConfigureTransport = (_, transport) => { Console.WriteLine($"ConfigureTransport: {transport.GetType().Name}"); return transport; });""",
        };
        project
           .AddRocketsApp(targetFramework, Generator.Corvus)
           .AddFile(
                "app/Program.cs",
                RocketsApp
                   .Program(Generator.Corvus)
                   .Replace("builder.Services.AddRocketsClient();", registration, StringComparison.Ordinal)
                   .Replace("using System;", "using System;\nusing Corvus.Text.Json.OpenApi.HttpTransport;", StringComparison.Ordinal)
            );

        await project.Build("app");
        var output = await project.Run("app", RocketsApp.Environment(api));

        await project.VerifyResult(output, variant);
    }

    /// <summary>
    /// Build seam: without a configured base address, a Corvus client, which has no server to fall back to, fails when it is called.
    /// </summary>
    [Test]
    public async Task Should_Fail_To_Call_A_Client_Without_A_Base_Address()
    {
        using var project = new SdkTestProject(targetFramework);
        project.AddRocketsApp(targetFramework, Generator.Corvus).AddFile("app/Program.cs", RocketsApp.ProgramReportingFailure(Generator.Corvus));

        await project.Build("app");
        var output = await project.Run("app");

        await project.VerifyResult(output);
    }

    /// <summary>
    /// <c>CHIRO110</c>: Corvus generated no client class, so <c>AddRocketsClient()</c> would register nothing. Here the document isn't an
    /// OpenAPI document, which Corvus takes without an error.
    /// </summary>
    [Test]
    public async Task Should_Fail_When_Corvus_Generates_Nothing_To_Register()
    {
        using var project = new SdkTestProject(targetFramework);
        project.AddProject("lib/lib.csproj", project.CreateConsumer("Library").OpenApiClient(Generator.Corvus, "rockets.json")).AddFile("lib/rockets.json", "{}");

        await project.VerifyResult(await project.BuildDiagnostics("lib"));
    }

    /// <summary>
    /// Build seam: a project has the <c>using</c> directives of <c>ImplicitUsings</c>, which Corvus writes its code for, and the
    /// directives Chirograph adds to that code for a project without them are not in its way. No warning comes from the client's code.
    /// </summary>
    [Test]
    public async Task Should_Build_With_Implicit_Usings()
    {
        using var project = new SdkTestProject(targetFramework);
        project
           .AddProject(
                "lib/lib.csproj",
                project.CreateConsumer("Library").Property("ImplicitUsings", "enable").Property("Nullable", "enable").OpenApiClient(Generator.Corvus, "rockets.json")
            )
           .AddFile("lib/rockets.json", RocketsApi.Document);

        var build = await project.Build("lib");

        await project.VerifyResult(project.Diagnostics(build, ""));
    }
}
