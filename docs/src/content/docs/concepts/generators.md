---
title: Generators
description: Kiota, Refitter and Corvus compared, what each writes, the command line Chirograph runs, and the packages it adds to the project for each.
tags: [kiota, refitter, corvus]
sidebar:
    order: 2
---

A generator is the tool that turns a document into client code. Chirograph runs one of three, chosen per client with `Generator`. None
is a Roslyn source generator: each is a .NET tool that runs as a process during the build. See
[How generation runs](../how-generation-runs/).

|                        | Kiota                                                            | Refitter                                                                                     | Corvus                                                                                                                       |
| ---------------------- | ---------------------------------------------------------------- | -------------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------- |
| What it writes         | A client class, `<ClientName>`, with request builders and models | A [Refit](https://github.com/reactiveui/refit) interface, `I<ClientName>`, and its contracts | A client class and its interface for each tag of the document, `I<ClientName><Tag>Client`, and models on `Corvus.Text.Json` |
| A call looks like      | `await client.Rockets[id].GetAsync()`                            | `await client.GetRocket(id)`                                                                 | `await client.GetRocketAsync(id)`, whose response says which status it is (`response.TryGetOk(out var rocket)`)             |
| Package added          | `Microsoft.Kiota.Bundle`, and `Microsoft.Extensions.Http`        | `Refit.HttpClientFactory`                                                                    | `Corvus.Text.Json.OpenApi.HttpTransport`, and `Microsoft.Extensions.Http`                                                    |
| Without a base address | Uses the first server of the document                            | Needs one                                                                                    | Needs one                                                                                                                    |
| Tool package           | `Microsoft.OpenApi.Kiota`                                        | `Refitter`                                                                                   | `Corvus.Json.Cli`                                                                                                            |

Choose Kiota for a large API, or one whose shape changes often: its request builders follow the paths. Choose Refitter for a smaller
API where one method per operation reads better, or when you already use Refit. Choose
[Corvus](https://github.com/corvus-dotnet/Corvus.JsonSchema/blob/main/docs/OpenApi.md) when the cost of each call matters, or when the
client should hold the document to its word: its models read and write UTF-8 JSON without allocating an object graph, validate
against the document's schemas, and a response is a type with a case for each status the document declares.

## Corvus

Corvus names its classes after the document, not after the client, so a Corvus client differs from the other two in a few ways:

- **One class for each tag.** The operations tagged `Rockets` are `IRocketsClientRocketsClient`, those tagged `Launch Pads`
  `IRocketsClientLaunchPadsClient`, and those without a tag `IRocketsClientDefaultClient`. An ASP.NET Core Minimal API tags its
  operations with the name of its project. `Add<ClientName>()` registers every one of them; Chirograph reads their names from the
  code Corvus wrote.
- **A namespace of its own.** Corvus writes a helper class of one name into `<Namespace>.Models`, so two Corvus clients, or a Corvus
  client and an [`AsyncApiClient`](#asyncapi), can't share a namespace. A namespace that ends in `.Corvus` hides the `Corvus`
  libraries from the generated code, which doesn't compile then.
- **An analyzer comes with it.** `Corvus.Text.Json` brings analyzers to the project, which suggest UTF-8 literals in your own code
  (`CTJ001`).
- **A document Corvus can't read is [`CHIRO110`](../../reference/diagnostics/#chiro110).** Corvus exits without an error and
  without code for a file that isn't an OpenAPI document.

Corvus writes its code for a project with `ImplicitUsings`. Chirograph adds the `using` directives a project without them is
missing to each generated file, so a client builds either way.

## AsyncAPI

Corvus also generates [messaging code from an AsyncAPI document](https://github.com/corvus-dotnet/Corvus.JsonSchema/blob/main/docs/AsyncApi.md):
producers, consumers and the types of their messages. That is an item of its own, [`AsyncApiClient`](../../reference/asyncapiclient/),
which has no `Generator` to choose. See [AsyncAPI](../asyncapi/).

## The packages added to the project

The generated code needs a runtime library, which Chirograph adds as an implicit `PackageReference` when at least one client uses the
generator:

- **Kiota**: `Microsoft.Kiota.Bundle`, and `Microsoft.Extensions.Http` for the registration. A project that also has a Refitter client
  doesn't get `Microsoft.Extensions.Http`: `Refit.HttpClientFactory` brings it, possibly at a newer version than the one Chirograph
  was packed with, and adding the older one would be a downgrade (NU1605).
- **Refitter**: `Refit.HttpClientFactory`, which brings Refit, its source generator and `Microsoft.Extensions.Http`.
- **Corvus**: `Corvus.Text.Json.OpenApi.HttpTransport`, which brings `Corvus.Text.Json` and its analyzers, and
  `Microsoft.Extensions.Http` as for Kiota.
- **An `AsyncApiClient`**: `Corvus.Text.Json.AsyncApi`. A project that targets a framework before .NET 11, isn't a web or worker
  project and references no `Microsoft.Extensions.*` package gets `Microsoft.Extensions.DependencyInjection.Abstractions` too, for the
  registration. .NET 11 has it in the framework.
- **`Authentication="Azure"`** on any client: `Azure.Identity`.
- **`Authentication="ClientCredentials"`** on any client: `Duende.AccessTokenManagement` 4.x, which brings
  `Microsoft.Extensions.Http` (so a Kiota client's isn't added) and `Microsoft.Extensions.Http.Resilience` (so the registration's
  [resilience](../registration/#resilience) block is written too, off unless `Resilience` is `true` or an object of its settings).

A package the project references itself wins: its own `PackageReference` and its version are left alone, and Chirograph adds nothing.
So reference a package yourself to choose its version, or set the matching [property](../../reference/properties/).

Under [Central Package Management](https://learn.microsoft.com/nuget/consume-packages/central-package-management)
(`ManagePackageVersionsCentrally`), a package that has a `PackageVersion` gets a plain `PackageReference`, without a version and not
implicit, so the central version wins. A package without a `PackageVersion` keeps the implicit reference at Chirograph's version, which
NuGet allows. So pin a package in `Directory.Packages.props` to choose its version; the project doesn't need to reference it.

## What Chirograph passes

Kiota runs as:

```sh
kiota generate --language CSharp --openapi <document> --class-name <ClientName> --namespace-name <Namespace> \
  --output <client folder>/generated --clean-output --exclude-backward-compatible --log-level Warning <Options>
```

Refitter runs with a settings file Chirograph writes, `<ClientName>.refitter`, which sets the document, the namespace, the interface
name (`useOpenApiTitle` off), cancellation tokens on every method and, from the client's `OptionalParameters`, whether the parameters
the document doesn't require are optional arguments (`optionalParameters`):

```sh
refitter --settings-file <client folder>/<ClientName>.refitter --output <client folder>/generated/<ClientName>.cs \
  --no-logging --no-banner --simple-output <Options>
```

Corvus runs as:

```sh
corvusjson openapi-client <document> --rootNamespace <Namespace> --clientName <ClientName> \
  --outputPath <client folder>/generated --force <Options>
```

and for an `AsyncApiClient` as:

```sh
corvusjson asyncapi-generate <document> --rootNamespace <Namespace> --outputPath <client folder>/generated \
  --mode <Mode> --force <Options>
```

`Options` goes last, so you can add to what Chirograph passes to Kiota or Corvus. Don't change the output, the class name or the namespace there:
the registration expects them. Refitter ignores every option but `--output` and `--silent` when it is given a settings file, so
`Options` changes little for a Refitter client: what Chirograph supports of Refitter's settings is metadata of its own, such as
`OptionalParameters`.

## Versions

Each Chirograph release is packed with a version of each tool and of each package it adds. Set `ChirographKiotaVersion`,
`ChirographRefitterVersion` or `ChirographCorvusVersion` to run another version of a tool; the [properties](../../reference/properties/) list them all. A different
tool version generates every client of that generator again.
