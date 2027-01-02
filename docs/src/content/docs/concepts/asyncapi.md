---
title: AsyncAPI
description: What an AsyncApiClient item generates with Corvus, what Add<ClientName>() registers, and what the application registers itself - the transport of its broker and the handlers of its consumers.
tags: [corvus, asyncapi]
sidebar:
    order: 4
---

An [`AsyncApiClient`](../../reference/asyncapiclient/) item generates the messaging code of one AsyncAPI document with
[Corvus](https://github.com/corvus-dotnet/Corvus.JsonSchema/blob/main/docs/AsyncApi.md): a producer for what the application sends,
a consumer for what it receives, and the types of the messages.

```xml
<ItemGroup>
  <AsyncApiClient Include="asyncapi/rockets.yaml" ClientName="RocketEvents" Namespace="MyApp.Rockets.Events" />
</ItemGroup>
```

It shares everything with an `OpenApiClient` that doesn't depend on HTTP: the [sources](../sources/) (a file or a URL, with its
[document cache](../document-cache/)), [how generation runs](../how-generation-runs/), and the Dovetail joint.

## What is generated

Corvus names the classes after the operations of the document. For an operation `publishRocketLaunched` that sends and an operation
`receiveLaunchScheduled` that receives:

| Type                                       | What it is                                                                                           |
| ------------------------------------------ | ---------------------------------------------------------------------------------------------------- |
| `PublishRocketLaunchedProducer`            | `PublishRocketLaunchedAsync(payload, …)`, with the parameters of the channel's address as arguments. |
| `ReceiveLaunchScheduledConsumer`           | `StartAsync()` subscribes and hands each message to the handler, `StopAsync()` ends it.              |
| `IReceiveLaunchScheduledHandler`           | What the application implements: `HandleLaunchScheduledAsync(payload, cancellationToken)`.           |
| `…WithDeliveryContextConsumer`, `…Handler` | The same consumer for a handler that settles each message itself.                                    |
| `<Namespace>.Models.*`                     | The payloads, on `Corvus.Text.Json`.                                                                 |

`Mode` chooses the side: `Producer`, `Consumer` or `Both`, the default. An operation id becomes the name of a class, so one with a
dot or a hyphen in it gives code that doesn't compile.

## What the registration registers

```csharp
public static IServiceCollection AddRocketEvents(this IServiceCollection services);
```

`AddRocketEvents()` registers each producer and each consumer as a singleton, unless the application registered it already. It has
no options and reads no configuration: what a broker needs is the transport's.

The application registers the rest:

- **The transport**, an `IMessageTransport` of the Corvus package of its broker (`Corvus.Text.Json.AsyncApi.Kafka`, `.RabbitMq`,
  `.AzureServiceBus`, …), keyed with the name of the client for this client alone, or unkeyed for all. Without one, resolving a
  producer or consumer throws an `InvalidOperationException` that says so.
- **The handler** of each consumer, such as `IReceiveLaunchScheduledHandler`.
- **An `IMessageAuthenticationProvider`**, if the broker needs one, keyed or unkeyed the same way.

```csharp
builder.Services.AddSingleton<IMessageTransport>(new KafkaMessageTransport(…));
builder.Services.AddSingleton<IReceiveLaunchScheduledHandler, LaunchScheduledHandler>();
builder.Services.AddRocketEvents();
```

Nothing starts a consumer: call `StartAsync()` where the application wants to receive, from a hosted service for example.

```csharp
public sealed class LaunchService(PublishRocketLaunchedProducer producer)
{
    public ValueTask Launched(string rocketId) =>
        producer.PublishRocketLaunchedAsync(RocketLaunchedPayload.Build(serialNumber: "FALCON-9"u8), rocketId);
}
```

## What to know about Corvus 5.8

- `Mode="Consumer"` writes the handler interfaces and no consumer, which Chirograph reports as
  [`CHIRO110`](../../reference/diagnostics/#chiro110). Use `Both`.
- A document that says `asyncapi: 3.1.0` is refused ([`CHIRO107`](../../reference/diagnostics/#chiro107)). `Options="--specVersion 3.0"`
  reads it as 3.0.
- A client needs a namespace of its own, as a [Corvus OpenAPI client](../generators/#corvus) does.
