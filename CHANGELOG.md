# Changelog

All notable changes to Chirograph are recorded here. Release notes on GitHub are drafted by GitReleaseManager from the milestones.

## Unreleased

- The repository is scaffolded from Dovetail's conventions: build, lint, docs, release and agent tooling. No package yet.
- `Generator="Corvus"` generates an `OpenApiClient` with [Corvus](https://github.com/corvus-dotnet/Corvus.JsonSchema): a client for
  each tag of the document, registered by `Add<ClientName>()` over the client's named `HttpClient`.
- The `AsyncApiClient` item generates Corvus producers and consumers from an AsyncAPI document, and `Add<ClientName>()` registers
  them over the application's `IMessageTransport`. New diagnostics: `CHIRO110`, `CHIRO111` and `CHIRO112`.
