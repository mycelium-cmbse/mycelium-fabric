# Inter web font

Official project: <https://rsms.me/inter/> / <https://github.com/rsms/inter>

Release: **4.1** (font version string `Version 4.001;git-66647c0bb`, the Google Fonts build).
Source: the Fontsource package `@fontsource-variable/inter` 5.2.8 (OFL-1.1), file
`files/inter-latin-wght-normal.woff2`, copied unchanged and renamed `Inter-normal.woff2`:
<https://cdn.jsdelivr.net/npm/@fontsource-variable/inter@5.2.8/files/inter-latin-wght-normal.woff2>

The file is a subset: the normal variable face, weights 100 to 900, Latin characters only
(518 glyphs).

| File | SHA-256 |
| --- | --- |
| `Inter-normal.woff2` | `3100e775e8616cd2611beecfa23a4263d7037586789b43f035236a2e6fbd4c62` |

The full `InterVariable.woff2` of the release (352 KB) would push the `fabric-landing` ConfigMap
past the 256 KB last-applied annotation that `oc apply -k` writes, hence the subset.
This file is not in the `fabric-landing` generator.
