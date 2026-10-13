# Reverse proxy and HTTPS

OPDSy Server speaks plain HTTP on port 8080 and expects a reverse proxy to provide HTTPS. Passwords are sent with every OPDS request, so anything reachable from outside your home network must use HTTPS. Without it the server refuses credentials with `403 HTTPS required`, unless the request comes from a local network and `Opdsy:Security:AllowInsecureLocalHttp` is `true` (see the [security model](security.md#https-and-reverse-proxies)).

## How the server trusts a proxy

The proxy terminates TLS and forwards requests over HTTP with `X-Forwarded-For`, `X-Forwarded-Proto` and `X-Forwarded-Host`. The server only believes those headers from addresses listed in `Opdsy:Security:TrustedProxies`; from anywhere else they are ignored, so nobody can unlock plain HTTP by sending `X-Forwarded-Proto: https` themselves. When the list is empty, no forwarded header is honoured.

Two things must therefore be true:

1. the proxy's address, as the server sees it, is in `Opdsy__Security__TrustedProxies__0` (an address or a CIDR range; add `__1`, `__2` and so on for more);
2. the proxy sets `X-Forwarded-Proto` to `https`. Caddy, Traefik and nginx with the configuration below all do.

Links in feeds use the forwarded host and scheme, so clients see `https://books.example.com/...` addresses. Use a host name of its own for the server rather than a path prefix such as `/opds-server/`; path prefixes are not supported.

## Caddy with Docker Compose

[`deploy/docker-compose.caddy.yml`](../deploy/docker-compose.caddy.yml) runs the server behind [Caddy](https://caddyserver.com/), which obtains and renews certificates from Let's Encrypt on its own. The two containers share a network with fixed addresses, so the server trusts exactly the Caddy container (`172.31.254.2`). The server's port is not published on the host at all; only Caddy's ports 80 and 443 are.

[`deploy/Caddyfile`](../deploy/Caddyfile):

```caddyfile
{$OPDSY_DOMAIN:localhost} {
    reverse_proxy opdsy-server:8080
}
```

To use it:

1. Point a DNS name, for example `books.example.com`, at your public address and forward ports 80 and 443 on your router to the Docker host. Let's Encrypt needs to reach port 80 or 443 to issue the certificate.
2. Start both containers:

   ```sh
   OPDSY_DOMAIN=books.example.com BOOKS_PATH=/path/to/books \
     docker compose -f deploy/docker-compose.caddy.yml up -d --build
   ```

3. Open `https://books.example.com/admin` and complete the set-up wizard, then add `https://books.example.com/opds/v2` to your reading apps.

Without `OPDSY_DOMAIN`, Caddy serves `https://localhost` with a certificate from its own local authority, which browsers and reading apps do not trust. That is useful to try the set-up but not for real use.

If `172.31.254.0/24` is already used on your host, change the subnet and both addresses in the Compose file, and `Opdsy__Security__TrustedProxies__0` with them.

## Caddy, Traefik or nginx on another host or outside Docker

Set `Opdsy__Security__TrustedProxies__0` to the address the proxy connects from, as the server sees it. With the default `deploy/docker-compose.yml`, a proxy running on the Docker host reaches the container through the gateway of the Compose network, which `docker network inspect deploy_default --format "{{(index .IPAM.Config 0).Gateway}}"` prints. Keep the server's port bound to the host only, for example `127.0.0.1:8080:8080`, so the proxy is the only way in.

A Caddyfile for a server on another machine:

```caddyfile
books.example.com {
    reverse_proxy 192.168.1.20:8080
}
```

nginx needs the headers set explicitly, response buffering off so large downloads and audiobook range requests stream, and a body limit that allows export archives of up to 256 MB to be imported:

```nginx
server {
    listen 443 ssl;
    http2 on;
    server_name books.example.com;
    ssl_certificate     /etc/ssl/books.example.com/fullchain.pem;
    ssl_certificate_key /etc/ssl/books.example.com/privkey.pem;

    location / {
        proxy_pass http://192.168.1.20:8080;
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto $scheme;
        proxy_set_header X-Forwarded-Host $host;
        proxy_buffering off;
        client_max_body_size 256m;
    }
}
```

Traefik sets the `X-Forwarded-*` headers by default; route a host rule to port 8080 of the container and trust the Traefik container's address.

The nginx and Traefik examples have not been tested; the Caddy Compose file has.

## Checking the set-up

From outside your network:

```sh
curl -sI https://books.example.com/opds/v2 | head -n 1
```

`HTTP/2 401` with a `WWW-Authenticate` header means TLS works and the server accepted the forwarded scheme. `403` with `HTTPS required` means the server does not trust the proxy: check that `TrustedProxies` contains the address the proxy connects from. A feed whose links start with `http://` means `X-Forwarded-Proto` is not reaching the server.
