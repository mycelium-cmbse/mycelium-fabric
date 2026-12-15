# Deploying Mycelium Fabric on OpenShift

```
                                                                    ┌──▶ concurrent-server :8080 ──▶ concurrent-server-postgres :5432
client ──HTTPS──▶ OpenShift router ──TLS passthrough──▶ fabric-nginx :8443 ──HTTP──┤    (/ : Systems Modeling API)    (PostgreSQL 18, own PVC)
                  (Route "fabric")                      (terminates TLS)            └──▶ further Fabric components, each on its own path
```

One nginx, one Route and one certificate serve every Fabric component under `PUBLIC_HOST`; nginx routes each request to a component by its path. Only the Concurrent Server is deployed for now, at the root, since the Systems Modeling API defines its endpoints there (`/projects/…`). nginx answers the bare `/` itself with a static landing page, and serves its files under `/landing/`.

The OpenShift router does not decrypt anything: it forwards the encrypted stream to nginx, which holds the certificate and proxies plain HTTP to the components. Each component is reachable only from nginx and its database only from the component (NetworkPolicy). The Concurrent Server trusts `X-Forwarded-*` headers only from the pod network (`ReverseProxy__KnownNetwork`), which is what makes the pagination `Link` headers advertise `https://<PUBLIC_HOST>`.

The API is **anonymous**: anyone who can reach `PUBLIC_HOST` can read and change every project.

| File | Content |
|---|---|
| `kustomization.yaml` | The values you edit: namespace, image tags, public host name, pod network CIDR |
| `nginx.yaml`, `nginx.conf` | The shared nginx: Deployment, Service and configuration (one `upstream` and `location` per component, plus the two landing page locations) |
| `landing/` | The landing page nginx serves at `/`: one HTML page, its stylesheet, the Inter font with its licence, the icon and the Starion logo; `SOURCE.md` records where the font comes from and is not served |
| `route.yaml` | The public entry point (TLS passthrough, HTTP redirected to HTTPS) |
| `network-policies.yaml` | Router → nginx → each component → its database, nothing else |
| `concurrent-server.yaml` | Concurrent Server Deployment and Service |
| `imagestream.yaml` | The Concurrent Server release the cluster follows, re-checked on GHCR every 15 minutes |
| `concurrent-server-postgres.yaml` | Its PostgreSQL StatefulSet, 10 Gi volume claim, and Service |

The Secrets are created by hand and never committed; see [Secrets](#secrets).

## Prerequisites

- The `oc` CLI, and an account allowed to create resources in the `mycelium-cmbse-fabric` project.
- A Concurrent Server release published on `ghcr.io/mycelium-cmbse/mycelium-fabric-concurrent-server`, with the package visibility set to **public** (GitHub → the package → *Package settings*); a new GHCR package is private.
- A host name. A name under the cluster's application domain (`<name>.apps.<cluster-domain>`) resolves to the router already; any other name needs a DNS CNAME to the router's canonical host name (`oc get route fabric -o jsonpath='{.status.ingress[0].routerCanonicalHostname}'`).
- A certificate and private key for that host name in PEM format, the certificate file containing the full chain (server certificate first, then intermediates). See [the certbot steps](#lets-encrypt-certificate-with-certbot) to obtain one from Let's Encrypt; they need the deployment running first, so start with a self-signed pair if you have nothing else.
- The cluster must be able to pull from `ghcr.io` and `docker.io`. If it only pulls through an internal mirror, change the image names in `kustomization.yaml` (`images[].newName`).
- A default StorageClass, or a `storageClassName` added to the volume claim template in `concurrent-server-postgres.yaml`.
- A project quota of at least 4 CPUs and 5 Gi of memory in limits (`oc describe quota`): the containers' limits add up to 3.25 CPUs and about 4.1 Gi, and an nginx rollout briefly runs a second nginx pod.

## Secrets

| Secret | Type | Keys | Read by | Required |
|---|---|---|---|---|
| `concurrent-server-postgres` | `Opaque` | `username`, `password` | PostgreSQL (to initialise the database owner) and the server (connection string) | Yes, before the first deployment |
| `fabric-tls` | `kubernetes.io/tls` | `tls.crt` (full chain), `tls.key` | nginx, at start-up | Yes, before the first deployment |
| `ghcr-pull` | `kubernetes.io/dockerconfigjson` | `.dockerconfigjson` | The kubelet, to pull the server image | Only if the GHCR package stays private |

Create them in the `mycelium-cmbse-fabric` project (`oc project mycelium-cmbse-fabric`), from a folder outside the repository. In Git Bash, run `export MSYS_NO_PATHCONV=1` first.

### `concurrent-server-postgres`

Any password works: the server receives it through the `PGPASSWORD` environment variable, never inside its connection string.

```bash
oc create secret generic concurrent-server-postgres \
  --from-literal=username=fabric \
  --from-literal=password="$(openssl rand -hex 24)"
```
```powershell
$Bytes = New-Object byte[] 24
[Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($Bytes)
$Password = -join ($Bytes | ForEach-Object { $_.ToString('x2') })
oc create secret generic concurrent-server-postgres --from-literal=username=fabric --from-literal=password=$Password
```

PostgreSQL reads this Secret only when it initialises an empty volume. Once the database exists, editing the Secret alone breaks the server's login; change the password in the database first, then the Secret, then restart the server:

```bash
NEW_PASSWORD="$(openssl rand -hex 24)"
oc exec -i statefulset/concurrent-server-postgres -- sh -c 'psql -U "$POSTGRES_USER" -d "$POSTGRES_DB"' <<< "ALTER USER fabric PASSWORD '$NEW_PASSWORD';"
oc create secret generic concurrent-server-postgres --from-literal=username=fabric --from-literal=password="$NEW_PASSWORD" --dry-run=client -o yaml | oc apply -f -
oc rollout restart deployment/concurrent-server
```

The user name cannot be changed this way: keep `fabric`, or start again from an empty volume.

### `fabric-tls`

The certificate for `PUBLIC_HOST`, in PEM format, with the full chain in `fullchain.pem` (server certificate first, then intermediates):

```bash
oc create secret tls fabric-tls --cert=fullchain.pem --key=privkey.pem
```

Let's Encrypt can only validate the host name once nginx answers on it, so for the first deployment, without another certificate, create a self-signed one and replace it afterwards with [the certbot steps](#lets-encrypt-certificate-with-certbot):

```bash
HOST_NAME=mycelium-fabric.apps.ocp4.innershift.sodigital.io
openssl req -x509 -newkey rsa:2048 -nodes -days 30 -subj "/CN=$HOST_NAME" -addext "subjectAltName=DNS:$HOST_NAME" \
  -keyout privkey.pem -out fullchain.pem
oc create secret tls fabric-tls --cert=fullchain.pem --key=privkey.pem
rm fullchain.pem privkey.pem
```

nginx reads the certificate only at start-up: after replacing the Secret, run `oc rollout restart deployment/fabric-nginx`.

### `ghcr-pull` (optional)

Only needed while the GHCR package is private. Use a GitHub personal access token (classic) with the `read:packages` scope, and link the Secret to the `default` service account the pods run as:

```bash
oc create secret docker-registry ghcr-pull --docker-server=ghcr.io --docker-username=<github-user> --docker-password=<token>
oc secrets link default ghcr-pull --for=pull
```

Delete it (`oc delete secret ghcr-pull`) once the package is public.

### Check

```bash
oc get secret concurrent-server-postgres fabric-tls
```

## Releasing an image

1. Set `<Version>` and `<PackageReleaseNotes>` in `Mycelium.Fabric.ConcurrentServer/Mycelium.Fabric.ConcurrentServer.csproj` and merge to `development`.
2. Run the **GitHub release** workflow (*Actions* → *GitHub release* → *Run workflow*), choose the component `concurrent-server` and enter the same version. It tags `concurrent-server-<version>` and creates a draft release.
3. Publish the draft. The **Container image** workflow then pushes `ghcr.io/mycelium-cmbse/mycelium-fabric-concurrent-server:<version>`, moves `latest` when it is the highest stable Concurrent Server release, and attaches the SBOM to the release.

The `functional-data-server` component releases the same way, to `ghcr.io/mycelium-cmbse/mycelium-fabric-functional-data-server`; it has no deployment yet.

## First deployment

1. **Log in.** In the web console, open your user menu → *Copy login command*, then run the `oc login --token=… --server=…` it shows.

2. **Select the project.** `oc project mycelium-cmbse-fabric`.

3. **Find the pod network.** Run `oc get network.config.openshift.io cluster -o jsonpath='{.status.clusterNetwork[*].cidr}'`. If you are not allowed to, ask the administrators for the *cluster network CIDR*; the OpenShift default is `10.128.0.0/14`.

4. **Edit `kustomization.yaml`.** Set `PUBLIC_HOST` to the host name (no scheme, no port), and `POD_NETWORK_CIDR` to the value from step 3.

5. **Create the Secrets** `concurrent-server-postgres` and `fabric-tls`, and `ghcr-pull` if the package is private, as described in [Secrets](#secrets).

6. **Preview, then validate against the cluster.**
   ```bash
   oc kustomize deploy/openshift
   oc apply -k deploy/openshift --dry-run=server
   ```

7. **Deploy.**
   ```bash
   oc apply -k deploy/openshift
   oc rollout status statefulset/concurrent-server-postgres
   oc rollout status deployment/concurrent-server
   oc rollout status deployment/fabric-nginx
   ```
   The server restarts until PostgreSQL accepts connections, then migrates the schema before it reports ready.

8. **Verify.**
   ```bash
   curl -s "https://<PUBLIC_HOST>/healthz?through=nginx"
   curl -sI http://<PUBLIC_HOST>/healthz | grep -iE "^HTTP|location"
   oc logs deployment/concurrent-server | grep "Request finished.*through=nginx"
   ```
   The first must print `Healthy`; the second must redirect to `https://`. The log line must show `https://<PUBLIC_HOST>/healthz?through=nginx` (the probes' own requests show `http://`, since they bypass nginx): the server sees the request as HTTPS only when it trusts nginx's forwarded headers, and it builds the pagination `Link` URLs from that.

   The landing page comes from nginx itself, without the server:
   ```bash
   curl -s https://<PUBLIC_HOST>/ | grep "<title>"
   ```
   It must print `<title>Mycelium Fabric</title>`. Its version numbers are placeholders until the server exposes them.

## Let's Encrypt certificate with certbot

Let's Encrypt validates the host name by fetching `http://<PUBLIC_HOST>/.well-known/acme-challenge/<token>` from the internet; the Route redirects it to HTTPS and nginx answers it from `/tmp/acme` in its own pod. Certificates last 90 days and Let's Encrypt sends no expiry reminders: renew every 60 days by repeating steps 2–4.

Each step is given for bash (Linux, macOS) and Windows PowerShell; run them from a folder outside the repository. `docker` works in place of `podman`. In Git Bash, use the bash commands after `export MSYS_NO_PATHCONV=1`, and prefix the interactive certbot command with `winpty`.

1. **Once:** `podman volume create certbot`. The volume keeps the Let's Encrypt account and certificates between renewals.

2. **Request the certificate.** Add `--dry-run` to rehearse against the Let's Encrypt staging service first; failed real attempts count against rate limits. The first run asks for an e-mail address and acceptance of the terms.
   ```bash
   HOST_NAME=mycelium-fabric.apps.ocp4.innershift.sodigital.io
   podman run -it --rm -v certbot:/etc/letsencrypt docker.io/certbot/certbot certonly --manual --preferred-challenges http -d "$HOST_NAME"
   ```
   ```powershell
   $HostName = 'mycelium-fabric.apps.ocp4.innershift.sodigital.io'
   podman run -it --rm -v certbot:/etc/letsencrypt docker.io/certbot/certbot certonly --manual --preferred-challenges http -d $HostName
   ```

3. **Publish the challenge.** certbot prints a line of data and a URL ending in a token, then waits: do not press Enter yet. In a second terminal, write the data into nginx and check it is served:
   ```bash
   HOST_NAME=mycelium-fabric.apps.ocp4.innershift.sodigital.io
   TOKEN='<token, the last part of the URL>'
   DATA='<data>'
   oc exec deploy/fabric-nginx -- sh -c "mkdir -p /tmp/acme/.well-known/acme-challenge && printf %s $DATA > /tmp/acme/.well-known/acme-challenge/$TOKEN"
   curl -skL "http://$HOST_NAME/.well-known/acme-challenge/$TOKEN"
   ```
   ```powershell
   $HostName = 'mycelium-fabric.apps.ocp4.innershift.sodigital.io'
   $Token = '<token, the last part of the URL>'
   $Data = '<data>'
   oc exec deploy/fabric-nginx -- sh -c "mkdir -p /tmp/acme/.well-known/acme-challenge && printf %s $Data > /tmp/acme/.well-known/acme-challenge/$Token"
   curl.exe -skL "http://$HostName/.well-known/acme-challenge/$Token"
   ```
   When `curl` prints the data, press Enter in certbot. The file is lost if the nginx pod restarts in between; write it again.

4. **Install it.** certbot stores the files as links inside the volume; read them through a container, which follows the links. PowerShell copies them through a mounted folder because its `>` would re-encode them.
   ```bash
   podman run --rm -v certbot:/le --entrypoint cat docker.io/certbot/certbot /le/live/$HOST_NAME/fullchain.pem > fullchain.pem
   podman run --rm -v certbot:/le --entrypoint cat docker.io/certbot/certbot /le/live/$HOST_NAME/privkey.pem > privkey.pem
   oc create secret tls fabric-tls --cert=fullchain.pem --key=privkey.pem --dry-run=client -o yaml | oc apply -f -
   oc rollout restart deployment/fabric-nginx
   rm fullchain.pem privkey.pem
   ```
   ```powershell
   podman run --rm -v certbot:/le -v "${PWD}:/out" --entrypoint sh docker.io/certbot/certbot -c "cp -L /le/live/$HostName/fullchain.pem /le/live/$HostName/privkey.pem /out/"
   oc create secret tls fabric-tls --cert=fullchain.pem --key=privkey.pem --dry-run=client -o yaml | oc apply -f -
   oc rollout restart deployment/fabric-nginx
   Remove-Item fullchain.pem, privkey.pem
   ```
   The site now passes `curl -sI https://<PUBLIC_HOST>/healthz` without `-k`. `podman run --rm -v certbot:/etc/letsencrypt docker.io/certbot/certbot certificates` shows the expiry date.

## Adding a component behind nginx

1. Add its manifests (Deployment, Service, and its own database if it has one) to `resources` in `kustomization.yaml`, an ImageStream for its image to `imagestream.yaml`, and the `image.openshift.io/triggers` annotation to its Deployment, as for the Concurrent Server.
2. In `nginx.conf`, add an `upstream` for its Service and a `location` for its path prefix, with the same `proxy_set_header` lines as the Concurrent Server's. The prefix must not collide with a Systems Modeling API path, nor with `/landing/`, which holds the landing page files. If nginx strips the prefix (`proxy_pass http://<upstream>/;`), the component sees root-relative paths and must be told its public base path to build absolute links.
3. In `network-policies.yaml`, allow the component's port from `fabric-nginx`, and its database's port only from the component.
4. Apply: the changed ConfigMap rolls nginx automatically.

## Day-to-day operations

- **Upgrade the server.** Automatic: the ImageStream re-checks `ghcr.io/mycelium-cmbse/mycelium-fabric-concurrent-server:latest` every 15 minutes (the cluster's import interval), and the Deployment's trigger rolls out each new image it finds. Only stable releases move `latest`. To upgrade at once, run `oc import-image concurrent-server:latest`. `oc get istag concurrent-server:latest` shows the image currently followed. A new release migrates the schema at start-up as soon as it is published, so back up the database before publishing a release that changes the schema.
- **Pin or roll back.** Set `from.name` in `imagestream.yaml` to a release tag, for example `ghcr.io/mycelium-cmbse/mycelium-fabric-concurrent-server:0.1.0`, then `oc apply -k deploy/openshift`; the trigger rolls the server to it and automatic upgrades stop until `from.name` is back on `latest`. `oc rollout undo` does not work here, because the trigger restores the ImageStream's image. A schema migration is not undone by rolling back the image, so restore a backup taken before the upgrade if the previous release cannot read the migrated schema.
- **Apply restarts the server.** The trigger replaces the Deployment's `:latest` image with the exact image digest; every `oc apply -k` puts `:latest` back, so the server restarts, and the trigger may restart it once more.
- **Back up the database.**
  ```bash
  oc exec statefulset/concurrent-server-postgres -- sh -c 'pg_dump -U "$POSTGRES_USER" -d "$POSTGRES_DB" -Fc' > concurrent-server-$(date +%F).dump
  ```
- **Restore a backup** into the running database, server stopped:
  ```bash
  oc scale deployment/concurrent-server --replicas=0
  oc exec -i statefulset/concurrent-server-postgres -- sh -c 'pg_restore -U "$POSTGRES_USER" -d "$POSTGRES_DB" --clean --if-exists' < concurrent-server-<date>.dump
  oc scale deployment/concurrent-server --replicas=1
  ```
- **Open a SQL session.** `oc exec -it statefulset/concurrent-server-postgres -- sh -c 'psql -U "$POSTGRES_USER" -d "$POSTGRES_DB"'`.
- **Upgrade PostgreSQL.** A patch release (`18.x`) only needs `newTag` changed and applied. A major release cannot open the existing volume: dump, deploy the new major on an empty volume, restore.
- **Renew the certificate.** For Let's Encrypt, follow [the certbot steps](#lets-encrypt-certificate-with-certbot). Otherwise replace the Secret and restart nginx, which reads the certificate only at start-up:
  ```bash
  oc create secret tls fabric-tls --cert=fullchain.pem --key=privkey.pem --dry-run=client -o yaml | oc apply -f -
  oc rollout restart deployment/fabric-nginx
  ```
- **Change nginx configuration or the landing page.** Edit `nginx.conf` or a file in `landing/` and apply; the generated ConfigMap name changes, which rolls nginx automatically.
- **Logs.** `oc logs deployment/concurrent-server`, `oc logs statefulset/concurrent-server-postgres` and `oc logs deployment/fabric-nginx` (add `-f` to follow).
- **Status.** `oc get pods,svc,route,pvc`; `oc describe pod <name>` shows probe failures and scheduling events.
- **Remove everything.** `oc delete -k deploy/openshift`, then `oc delete secret fabric-tls concurrent-server-postgres` (and `ghcr-pull` if you created it). The volume claim survives the StatefulSet: `oc delete pvc data-concurrent-server-postgres-0` deletes the data for good.

## Troubleshooting

| Symptom | Cause |
|---|---|
| Server pod `ImagePullBackOff`, or `oc describe is concurrent-server` shows an import error | The tag in `imagestream.yaml` does not exist on GHCR, or the package is not public |
| nginx or PostgreSQL pod `ImagePullBackOff` | Docker Hub unreachable or rate-limited: use a mirror (`images[].newName`) |
| No PostgreSQL pod at all, `oc describe statefulset concurrent-server-postgres` shows `exceeded quota` | The containers' limits exceed the project quota: lower `resources.limits` or ask for a larger quota |
| PostgreSQL pod `Pending` | The volume claim is not bound: no default StorageClass, or quota exhausted (`oc describe pvc data-concurrent-server-postgres-0`) |
| PostgreSQL pod `CreateContainerConfigError` | The `concurrent-server-postgres` Secret is missing |
| Server pod restarts, log `password authentication failed` | The Secret was changed after the database was initialised |
| Server pod restarts after `Applying SQL schema script …` | The migration failed: the exception follows in the log |
| nginx `CrashLoopBackOff`, log `cannot load certificate` | `fabric-tls` missing, or the key does not match the certificate |
| Client gets `400 Bad Request` | The host name used differs from `PUBLIC_HOST` (`AllowedHosts`) |
| Server pod never ready, probe `400` | Same as above, from the probe's `Host` header |
| `Request finished` log lines or `Link` header URLs show `http://` | `POD_NETWORK_CIDR` does not contain nginx's pod IP (`oc get pod -o wide`) |
| Client gets `413 Request Entity Too Large` | The commit is larger than `client_max_body_size` in `nginx.conf` |
| Route `Application is not available` | nginx not ready, or `PUBLIC_HOST` DNS points elsewhere |
| `/` returns `404`, or the landing page has no style | A file of `landing/` is missing from the `fabric-landing` generator in `kustomization.yaml`, or the `landing` volume is missing from `nginx.yaml` |

## Limits of this setup

- **Anonymous access.** There is no authentication in front of or inside the server.
- **One PostgreSQL instance** on a single volume, without replication or scheduled backups.
- **Client addresses.** A passthrough Route is plain TCP, so nginx and the server see the router's address instead of the client's. Preserving it requires the PROXY protocol on the cluster's ingress controller, a cluster-wide administrator setting.
