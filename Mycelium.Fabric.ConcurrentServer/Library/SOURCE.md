# SysML v2 and KerML standard model libraries (XMI)

Official project: <https://github.com/Systems-Modeling/SysML-v2-Release>

The repository does not hold the libraries. The build of `Mycelium.Fabric.ConcurrentServer` fetches, for each `StandardLibraryRelease`
item of its project file, the release's `sysml.library.xmi` folder and the repository's root `LICENSE` (the complete Eclipse Public
License 2.0) unmodified, at the pinned commit, and ships them in `Resources/StandardLibrary/<release>/` of the build and publish output,
the license as `LICENSE.txt`. The image therefore carries the libraries, and the server needs no network access to provision them. The
folder name is the release that the server seeds and tags.

Shipped release: **2026-10**, tag `2026-10`, commit `15e8a465123a86a928d0021febdcaddcd8294679`.

The release README licenses every KerML and SysML v2 model of the repository under the EPL 2.0, by:

- Copyright © 2019-2021 California Institute of Technology (Jet Propulsion Laboratory)
- Copyright © 2019-2026 DEKonsult
- Copyright © 2019-2021 IncQuery Labs Ltd.
- Copyright © 2019-2026 Intercax LLC
- Copyright © 2019-2021 Itemis
- Copyright © 2019-2026 Mgnite Inc.
- Copyright © 2019-2026 Model Driven Solutions, Inc.
- Copyright © 2019-2026 SAF Consulting
- Copyright © 2022 Siemens AG
- Copyright © 2021-2025 Twingineer LLC

To ship a later release, add a `StandardLibraryRelease` item with its full commit SHA, review the license and the copyright holders of the
new release, and update this file. Moving library projects that already hold a release to a newer one is not supported yet.
