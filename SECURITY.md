# Security Policy

## Supported versions

| Version | Supported |
|---|---|
| 0.1.x | Yes (current release) |

## Important: intended use

David's Cardboard is a hobby project designed for a **trusted private LAN**. By design it has:

- **no authentication or authorisation**;
- **no TLS** (plain HTTP and WebSocket);
- powerful capabilities for anyone who can reach port 8765: screen capture streaming, keyboard/mouse input binding, simulated input and profile changes.

Do not expose the server to the Internet or to untrusted networks. See [Security and limitations](docs/security-and-limitations.md) for the full model.

## Reporting a vulnerability

Please report security issues **privately** using GitHub's private vulnerability reporting:

1. Open the repository's **Security** tab.
2. Click **Report a vulnerability** (or go directly to <https://github.com/deaddavi/davids-cardboard/security/advisories/new>).

Include a description, reproduction steps and the affected version/commit. Please avoid sharing details publicly until a fix has been released.

This is a volunteer-maintained project: reports are usually acknowledged within a few days and fixed in the next patch release when applicable. Issues that only restate the documented LAN-only/no-auth design are not considered vulnerabilities, but suggestions to improve the documentation are welcome.
