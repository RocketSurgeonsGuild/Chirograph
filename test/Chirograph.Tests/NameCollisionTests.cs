using Chirograph.Tests.Scaffolding;

namespace Chirograph.Tests;

/// <summary>
/// Build seam: the registration Chirograph writes compiles beside a package that has a class of the same full name as one of Microsoft's.
/// StrawberryShake.Transport.Http has a <c>Microsoft.Extensions.DependencyInjection.HttpClientBuilderExtensions</c>, so that class can't
/// be named in a project that references both (CS0433).
/// </summary>
[TargetFrameworks]
public class NameCollisionTests(string targetFramework) : LoggerTest<TestRecord>(TestRecord.Create())
{
    private const string StrawberryShakePackage = "StrawberryShake.Transport.Http";
    private const string HttpPackage = "Microsoft.Extensions.Http";

    [Test]
    [Arguments(Generator.Kiota)]
    [Arguments(Generator.Refitter)]
    public async Task Should_Compile_Beside_StrawberryShake(Generator generator)
    {
        using var project = new SdkTestProject(targetFramework);
        var app = project
                 .CreateConsumer("Library")
                 .OpenApiClient(generator, "rockets.json", "RocketsClient")
                 .ItemPackageReference(StrawberryShakePackage, Config.CentralPackageVersion(StrawberryShakePackage, targetFramework))
                  // StrawberryShake asks for the newest Microsoft.Extensions.Http on every framework, so the consumer names it
                 .ItemPackageReference(HttpPackage, Config.CentralPackageVersion(HttpPackage, "net11.0"));
        project.AddProject("app/app.csproj", app).AddFile("app/rockets.json", RocketsApi.Document);

        // the build has to succeed
        await project.Build("app");
    }
}
