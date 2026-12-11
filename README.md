# mycelium-fabric

Mycelium Fabric is the server tier of the Mycelium platform: it holds the SysML v2 models, arbitrates concurrent change and exposes the models over the [OMG Systems Modeling API and Services](https://www.omg.org/spec/SystemsModelingAPI/1.0) REST/HTTP interface.

## Concurrent Design

Concurrent Design lets the engineers of every discipline work on one shared system model at the same time, instead of handing documents from one discipline to the next. Mycelium applies the method on top of the SysML v2 language, and Fabric is where those concurrent changes meet.

## Components

| Project | Content |
|---|---|
| `Mycelium.Fabric.ConcurrentServer` | The Systems Modeling API server, on PostgreSQL |
| `Mycelium.Fabric.FunctionalDataServer` | The Functional Data microservice, on PostgreSQL |
| `Mycelium.Fabric.Mcp` | An MCP server exposing SysML v2 models to AI assistants |
| `Mycelium.Fabric.Common` | Helpers shared by the projects above |
| `Mycelium.Fabric.AppHost` | The .NET Aspire host that runs the servers and their databases locally |

The SysML v2 metamodel, serializers and data access come from [SysML2.NET](https://github.com/STARIONGROUP/SysML2.NET); the HTTP endpoints are [Carter](https://github.com/CarterCommunity/Carter) modules over ASP.NET Core.

## Build Status

Branch | Build Status
------- | :------------
Main | ![Build Status](https://github.com/mycelium-cmbse/mycelium-fabric/actions/workflows/CodeQuality.yml/badge.svg?branch=main)
Development | ![Build Status](https://github.com/mycelium-cmbse/mycelium-fabric/actions/workflows/CodeQuality.yml/badge.svg?branch=development)

## Code Quality

[![Quality Gate Status](https://sonarcloud.io/api/project_badges/measure?project=mycelium-cmbse_mycelium-fabric&metric=alert_status)](https://sonarcloud.io/summary/new_code?id=mycelium-cmbse_mycelium-fabric)
[![Coverage](https://sonarcloud.io/api/project_badges/measure?project=mycelium-cmbse_mycelium-fabric&metric=coverage)](https://sonarcloud.io/summary/new_code?id=mycelium-cmbse_mycelium-fabric)
[![Bugs](https://sonarcloud.io/api/project_badges/measure?project=mycelium-cmbse_mycelium-fabric&metric=bugs)](https://sonarcloud.io/summary/new_code?id=mycelium-cmbse_mycelium-fabric)
[![Code Smells](https://sonarcloud.io/api/project_badges/measure?project=mycelium-cmbse_mycelium-fabric&metric=code_smells)](https://sonarcloud.io/summary/new_code?id=mycelium-cmbse_mycelium-fabric)
[![Vulnerabilities](https://sonarcloud.io/api/project_badges/measure?project=mycelium-cmbse_mycelium-fabric&metric=vulnerabilities)](https://sonarcloud.io/summary/new_code?id=mycelium-cmbse_mycelium-fabric)
[![Duplicated Lines (%)](https://sonarcloud.io/api/project_badges/measure?project=mycelium-cmbse_mycelium-fabric&metric=duplicated_lines_density)](https://sonarcloud.io/summary/new_code?id=mycelium-cmbse_mycelium-fabric)
[![Lines of Code](https://sonarcloud.io/api/project_badges/measure?project=mycelium-cmbse_mycelium-fabric&metric=ncloc)](https://sonarcloud.io/summary/new_code?id=mycelium-cmbse_mycelium-fabric)

## Build and Run

Requires the .NET 10 SDK, and a container engine (Docker or Podman) for the databases and the integration tests.

```bash
dotnet build Mycelium.Fabric.sln
dotnet test Mycelium.Fabric.sln
dotnet run --project Mycelium.Fabric.AppHost
```

The AppHost starts PostgreSQL and both servers, and opens the Aspire dashboard.

## Container Images and Deployment

The Concurrent Server and the Functional Data Server are released separately: the *GitHub release* workflow takes the component and its version, and publishing the release pushes its image to the GitHub Container Registry.

| Component | Image |
|---|---|
| Concurrent Server | `ghcr.io/mycelium-cmbse/mycelium-fabric-concurrent-server` |
| Functional Data Server | `ghcr.io/mycelium-cmbse/mycelium-fabric-functional-data-server` |

To build an image locally, from the repository root:

```bash
docker build -f Mycelium.Fabric.ConcurrentServer/Dockerfile -t mycelium-fabric-concurrent-server .
```

The OpenShift deployment, behind an nginx TLS proxy, is described in [deploy/openshift](deploy/openshift/README.md).

## Software Bill of Materials (SBOM) and Provenance

Every published image carries an SPDX SBOM and a build provenance attestation, and the SBOM is also attached to its GitHub release as a file, for deliveries where the attestations are not kept.

## License

Mycelium Fabric is provided to the community under the [Apache License 2.0](LICENSE).

## Contributions

Contributions to the code-base are welcome. Please read [CONTRIBUTING](.github/CONTRIBUTING.md) before submitting a pull request.
