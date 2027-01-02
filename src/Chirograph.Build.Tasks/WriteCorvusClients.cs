using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

namespace Chirograph.Build.Tasks;

/// <summary>
///     Writes <c>&lt;ClientName&gt;Clients.g.cs</c>, which registers the classes Corvus generated for a client. Their names come from the
///     document (an OpenAPI client class for each tag, an AsyncAPI producer or consumer for each operation), so they are only known once
///     the generator has run: the task reads them from the code it wrote.
/// </summary>
/// <remarks>
///     <para>
///         For an OpenAPI document (<see cref="Api" /> is <c>OpenApi</c>), each <c>public sealed class X : IX</c> whose constructor takes
///         an <c>IApiTransport</c> is registered as a singleton <c>IX</c> over the transport keyed with the name of the client.
///     </para>
///     <para>
///         For an AsyncAPI document (<c>AsyncApi</c>), each class whose constructor takes an <c>IMessageTransport</c> is registered as a
///         singleton: a producer, or a consumer with its handler from the container.
///     </para>
///     <para>
///         Corvus writes its code for a project with <c>ImplicitUsings</c>: it names <c>ReadOnlySpan&lt;T&gt;</c>, <c>ValueTask</c>,
///         <c>CancellationToken</c> and <c>Stream</c> without importing their namespaces. A project doesn't have to have them, and
///         Chirograph gives a project no global usings, so the task adds the <c>using</c> directives each generated file lacks.
///     </para>
/// </remarks>
[PublicAPI]
public sealed class WriteCorvusClients : Microsoft.Build.Utilities.Task
{
    private static readonly Regex OpenApiClass = new(
        @"public sealed class (?<class>[A-Za-z_]\w*) : (?<interface>I[A-Za-z_]\w*)\b",
        RegexOptions.CultureInvariant
    );

    private static readonly Regex AsyncApiConstructor = new(
        @"public (?<class>[A-Za-z_]\w*)\(IMessageTransport transport(?:, (?<handler>I[A-Za-z_]\w*) handler)?[,)]",
        RegexOptions.CultureInvariant
    );

    // what ImplicitUsings gives a project of Microsoft.NET.Sdk
    private static readonly string[] ImplicitUsings =
    [
        "System",
        "System.Collections.Generic",
        "System.IO",
        "System.Linq",
        "System.Net.Http",
        "System.Threading",
        "System.Threading.Tasks",
    ];

    /// <summary>The kind of document the code was generated from: <c>OpenApi</c> or <c>AsyncApi</c>.</summary>
    [Required]
    public string Api { get; set; } = "";

    /// <summary>The folder Corvus wrote its code into. Only the files at its top are read: the models are in a folder below.</summary>
    [Required]
    public string GeneratedDirectory { get; set; } = "";

    /// <summary>The file to write.</summary>
    [Required]
    public string OutputFile { get; set; } = "";

    /// <summary>The namespace of the client's code.</summary>
    [Required]
    public string Namespace { get; set; } = "";

    /// <summary>The name of the client.</summary>
    [Required]
    public string ClientName { get; set; } = "";

    /// <summary>The version of Chirograph, written into the generated code.</summary>
    public string ChirographVersion { get; set; } = "";

    /// <summary>
    ///     The classes the file registers, with the service they are registered as (<c>Service</c>) and, for an AsyncAPI consumer, its
    ///     handler (<c>Handler</c>). None when Corvus generated nothing to register.
    /// </summary>
    [Output]
    public ITaskItem[] Clients { get; private set; } = [];

    /// <inheritdoc />
    public override bool Execute()
    {
        var asyncApi = string.Equals(Api, "AsyncApi", StringComparison.OrdinalIgnoreCase);
        var clients = new List<ITaskItem>();
        if (Directory.Exists(GeneratedDirectory))
        {
            foreach (var file in Directory.EnumerateFiles(GeneratedDirectory, "*.cs", SearchOption.AllDirectories))
            {
                if (!string.Equals(Path.GetFullPath(file), Path.GetFullPath(OutputFile), StringComparison.OrdinalIgnoreCase))
                {
                    AddUsings(file);
                }
            }

            foreach (var file in Directory.EnumerateFiles(GeneratedDirectory, "*.cs", SearchOption.TopDirectoryOnly).OrderBy(z => z, StringComparer.Ordinal))
            {
                if (string.Equals(Path.GetFullPath(file), Path.GetFullPath(OutputFile), StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var code = File.ReadAllText(file);
                if (asyncApi)
                {
                    foreach (Match match in AsyncApiConstructor.Matches(code))
                    {
                        var item = new TaskItem(match.Groups["class"].Value);
                        item.SetMetadata("Service", match.Groups["class"].Value);
                        item.SetMetadata("Handler", match.Groups["handler"].Value);
                        clients.Add(item);
                    }
                }
                else if (OpenApiClass.Match(code) is { Success: true } match
                      && code.Contains($"public {match.Groups["class"].Value}(IApiTransport transport)"))
                {
                    var item = new TaskItem(match.Groups["class"].Value);
                    item.SetMetadata("Service", match.Groups["interface"].Value);
                    clients.Add(item);
                }
            }
        }

        Clients = [.. clients];
        GeneratedFile.Write(OutputFile, asyncApi ? AsyncApi(clients) : OpenApi(clients));
        return !Log.HasLoggedErrors;
    }

    /// <summary>Adds the implicit usings <paramref name="file" /> doesn't have, after the comment it begins with.</summary>
    private static void AddUsings(string file)
    {
        var lines = File.ReadAllLines(file).ToList();
        var missing = ImplicitUsings.Where(z => !lines.Contains($"using {z};")).Select(z => $"using {z};").ToList();
        if (missing.Count == 0)
        {
            return;
        }

        var at = lines.FindIndex(z => z.Trim() is { Length: > 0 } line && !line.StartsWith("//", StringComparison.Ordinal));
        lines.InsertRange(at < 0 ? lines.Count : at, missing);
        File.WriteAllLines(file, lines);
    }

    private string Header(string what) =>
        $$"""
          // <auto-generated>
          //     Written by Chirograph for the {{what}} {{ClientName}} (Corvus), from the code Corvus generated.
          // </auto-generated>
          #nullable enable

          namespace {{Namespace}};


          """;

    private string OpenApi(List<ITaskItem> clients)
    {
        var text = new StringBuilder(Header("OpenApiClient"));
        text.Append(
            $$"""
              /// <summary>Registers the client classes Corvus generated for {{ClientName}}, one for each tag of its OpenAPI document.</summary>
              [global::System.CodeDom.Compiler.GeneratedCode("Chirograph", "{{ChirographVersion}}")]
              internal static class {{ClientName}}Clients
              {
                  /// <summary>
                  ///     Registers each client class as a singleton of its interface, unless the interface is registered already. The classes
                  ///     keep no state but their transport, the <c>IApiTransport</c> keyed <c>"{{ClientName}}"</c>.
                  /// </summary>
                  internal static void Register(global::Microsoft.Extensions.DependencyInjection.IServiceCollection services)
                  {

              """
        );
        foreach (var client in clients)
        {
            text.Append(
                $$"""
                          global::Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.TryAddSingleton<global::{{Namespace}}.{{client.GetMetadata("Service")}}>(
                              services,
                              static (global::System.IServiceProvider provider) => new global::{{Namespace}}.{{client.ItemSpec}}(Transport(provider))
                          );

                  """
            );
        }

        text.Append(
            $$"""
                  }

                  private static global::Corvus.Text.Json.OpenApi.IApiTransport Transport(global::System.IServiceProvider services) =>
                      global::Microsoft.Extensions.DependencyInjection.ServiceProviderKeyedServiceExtensions.GetRequiredKeyedService<global::Corvus.Text.Json.OpenApi.IApiTransport>(
                          services,
                          "{{ClientName}}"
                      );
              }
              """
        );
        return text.ToString();
    }

    private string AsyncApi(List<ITaskItem> clients)
    {
        var text = new StringBuilder(Header("AsyncApiClient"));
        text.Append(
            $$"""
              /// <summary>Registers the producers and consumers Corvus generated for {{ClientName}}, one for each operation of its AsyncAPI document.</summary>
              [global::System.CodeDom.Compiler.GeneratedCode("Chirograph", "{{ChirographVersion}}")]
              internal static class {{ClientName}}Clients
              {
                  /// <summary>
                  ///     Registers each producer and consumer as a singleton, unless it is registered already. Each takes the
                  ///     <c>IMessageTransport</c> of the application (keyed <c>"{{ClientName}}"</c>, else unkeyed) and, when there is one, its
                  ///     <c>IMessageAuthenticationProvider</c>; a consumer also takes its handler and, when there is one, the
                  ///     <c>IMessageErrorPolicy</c>.
                  /// </summary>
                  internal static void Register(global::Microsoft.Extensions.DependencyInjection.IServiceCollection services)
                  {

              """
        );
        foreach (var client in clients)
        {
            var handler = client.GetMetadata("Handler");
            var arguments = handler.Length == 0
                ? "Transport(provider), authProvider: Resolve<global::Corvus.Text.Json.AsyncApi.IMessageAuthenticationProvider>(provider)"
                : $"Transport(provider), global::Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<global::{Namespace}.{handler}>(provider), errorPolicy: Resolve<global::Corvus.Text.Json.AsyncApi.IMessageErrorPolicy>(provider), authProvider: Resolve<global::Corvus.Text.Json.AsyncApi.IMessageAuthenticationProvider>(provider)";
            text.Append(
                $$"""
                          global::Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.TryAddSingleton<global::{{Namespace}}.{{client.ItemSpec}}>(
                              services,
                              static (global::System.IServiceProvider provider) => new global::{{Namespace}}.{{client.ItemSpec}}({{arguments}})
                          );

                  """
            );
        }

        text.Append(
            $$"""
                  }

                  private static global::Corvus.Text.Json.AsyncApi.IMessageTransport Transport(global::System.IServiceProvider services) =>
                      Resolve<global::Corvus.Text.Json.AsyncApi.IMessageTransport>(services)
                      ?? throw new global::System.InvalidOperationException(
                          "{{ClientName}} has no transport: register an IMessageTransport of the broker's Corvus.Text.Json.AsyncApi package, keyed \"{{ClientName}}\" for this client alone or unkeyed for all."
                      );

                  /// <summary>
                  ///     Resolves <typeparamref name="T" /> registered with the key <c>"{{ClientName}}"</c>, else unkeyed, else <c>null</c>.
                  /// </summary>
                  private static T? Resolve<T>(global::System.IServiceProvider services) where T : class =>
                      (services is global::Microsoft.Extensions.DependencyInjection.IKeyedServiceProvider keyed
                          ? (T?)keyed.GetKeyedService(typeof(T), "{{ClientName}}")
                          : null)
                      ?? (T?)services.GetService(typeof(T));
              }
              """
        );
        return text.ToString();
    }
}
