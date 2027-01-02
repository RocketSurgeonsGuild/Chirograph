using Microsoft.Build.Utilities.ProjectCreation;

namespace Chirograph.Tests.Scaffolding;

/// <summary>
/// The AsyncAPI document of the <c>AsyncApiClient</c> tests, and the throwaway application that uses what Corvus generates from it: the
/// client <c>RocketsEvents</c> in <c>Throwaway.Events</c>, with one operation that sends (<c>publishRocketLaunched</c>, on a channel
/// with a parameter) and one that receives (<c>receiveLaunchScheduled</c>).
/// </summary>
internal static class RocketsEvents
{
    /// <summary>The document, AsyncAPI 3.0 as JSON.</summary>
    public const string Document = """
        {
          "asyncapi": "3.0.0",
          "info": { "title": "Rockets Events", "version": "1.0.0" },
          "channels": {
            "rocketLaunched": {
              "address": "rockets.{rocketId}.launched",
              "parameters": { "rocketId": { "description": "The rocket." } },
              "messages": { "rocketLaunched": { "$ref": "#/components/messages/RocketLaunched" } }
            },
            "launchScheduled": {
              "address": "launches.scheduled",
              "messages": { "launchScheduled": { "$ref": "#/components/messages/LaunchScheduled" } }
            }
          },
          "operations": {
            "publishRocketLaunched": {
              "action": "send",
              "channel": { "$ref": "#/channels/rocketLaunched" },
              "messages": [{ "$ref": "#/channels/rocketLaunched/messages/rocketLaunched" }]
            },
            "receiveLaunchScheduled": {
              "action": "receive",
              "channel": { "$ref": "#/channels/launchScheduled" },
              "messages": [{ "$ref": "#/channels/launchScheduled/messages/launchScheduled" }]
            }
          },
          "components": {
            "messages": {
              "RocketLaunched": {
                "payload": {
                  "type": "object",
                  "required": ["serialNumber"],
                  "properties": { "serialNumber": { "type": "string" } }
                }
              },
              "LaunchScheduled": {
                "payload": {
                  "type": "object",
                  "required": ["rocketId"],
                  "properties": { "rocketId": { "type": "string", "format": "uuid" } }
                }
              }
            }
          }
        }
        """;

    /// <summary>The same document as YAML.</summary>
    public const string YamlDocument = """
        asyncapi: 3.0.0
        info:
          title: Rockets Events
          version: 1.0.0
        channels:
          rocketLaunched:
            address: rockets.{rocketId}.launched
            parameters:
              rocketId:
                description: The rocket.
            messages:
              rocketLaunched:
                $ref: '#/components/messages/RocketLaunched'
          launchScheduled:
            address: launches.scheduled
            messages:
              launchScheduled:
                $ref: '#/components/messages/LaunchScheduled'
        operations:
          publishRocketLaunched:
            action: send
            channel:
              $ref: '#/channels/rocketLaunched'
            messages:
              - $ref: '#/channels/rocketLaunched/messages/rocketLaunched'
          receiveLaunchScheduled:
            action: receive
            channel:
              $ref: '#/channels/launchScheduled'
            messages:
              - $ref: '#/channels/launchScheduled/messages/launchScheduled'
        components:
          messages:
            RocketLaunched:
              payload:
                type: object
                required: [serialNumber]
                properties:
                  serialNumber:
                    type: string
            LaunchScheduled:
              payload:
                type: object
                required: [rocketId]
                properties:
                  rocketId:
                    type: string
                    format: uuid
        """;

    /// <summary>Declares the client <c>RocketsEvents</c>, generated from <paramref name="include" />.</summary>
    public static ProjectCreator AsyncApiClient(
        this ProjectCreator project,
        string include,
        string clientName = "RocketsEvents",
        IReadOnlyDictionary<string, string?>? metadata = null
    )
    {
        // metadata wins over the defaults, and a null leaves the metadata out
        var all = new Dictionary<string, string?> { ["ClientName"] = clientName, ["Namespace"] = "Throwaway.Events" };
        foreach (var (name, value) in metadata ?? new Dictionary<string, string?>())
        {
            all[name] = value;
        }

        return project.ItemInclude("AsyncApiClient", include, metadata: all);
    }

    /// <summary>References Corvus's in-memory transport, at the version of the AsyncAPI runtime Chirograph adds.</summary>
    public static ProjectCreator InMemoryTransport(this ProjectCreator project) =>
        project.ItemPackageReference("Corvus.Text.Json.AsyncApi.Testing", Config.CentralPackageVersion("Corvus.Text.Json.AsyncApi", "netstandard2.0"));

    /// <summary>
    /// The application: it registers an in-memory transport, a handler and the client, publishes one message with the producer, starts
    /// the consumer, delivers one message to it, and writes what was published and what the handler got.
    /// </summary>
    public const string Program = """"
        using System;
        using System.Text;
        using System.Threading;
        using System.Threading.Tasks;
        using Corvus.Text.Json.AsyncApi;
        using Corvus.Text.Json.AsyncApi.Testing;
        using Microsoft.Extensions.DependencyInjection;
        using Microsoft.Extensions.Hosting;
        using Microsoft.Extensions.Logging;
        using Throwaway.Events;
        using Throwaway.Events.Models;

        var builder = Host.CreateApplicationBuilder(args);
        builder.Logging.ClearProviders();
        builder.Services.AddSingleton<InMemoryMessageTransport>();
        builder.Services.AddSingleton<IMessageTransport>(z => z.GetRequiredService<InMemoryMessageTransport>());
        builder.Services.AddSingleton<IReceiveLaunchScheduledHandler, Handler>();
        builder.Services.AddRocketsEvents();
        using var host = builder.Build();
        var transport = host.Services.GetRequiredService<InMemoryMessageTransport>();

        var producer = host.Services.GetRequiredService<PublishRocketLaunchedProducer>();
        await producer.PublishRocketLaunchedAsync(RocketLaunchedPayload.Build(serialNumber: "FALCON-9"u8), rocketId: "42");
        var published = transport.PublishedMessages[0];
        Console.WriteLine($"{nameof(PublishRocketLaunchedProducer)}: {published.Channel} {Encoding.UTF8.GetString(published.PayloadBytes)}");

        var consumer = host.Services.GetRequiredService<ReceiveLaunchScheduledConsumer>();
        await consumer.StartAsync();
        await transport.DeliverAsync<LaunchScheduledPayload>("launches.scheduled", """{"rocketId":"6f9619ff-8b86-d011-b42d-00cf4fc964ff"}"""u8.ToArray());
        await consumer.StopAsync();

        internal sealed class Handler : IReceiveLaunchScheduledHandler
        {
            public ValueTask HandleLaunchScheduledAsync(LaunchScheduledPayload payload, CancellationToken cancellationToken = default)
            {
                Console.WriteLine($"{nameof(ReceiveLaunchScheduledConsumer)}: {payload.RocketId}");
                return default;
            }
        }
        """";
}
