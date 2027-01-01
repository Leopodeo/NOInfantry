# Offline multiplayer simulation

Run from the VCS project root with PowerShell 7 or later.

```powershell
pwsh -NoProfile -File ./Tests/Simulation/Run.ps1
```

The runner compiles the current source in memory and exits on the first failure. A successful run prints the SHA-256 of `Source/Link.cs`, each assertion and the final count. It needs no game launch, staged files or network connection.

## What runs

The host and two clients each run their own `VcsLink`, `VcsRules` and passenger manifest state. The host uses the production ownership rule, calls its formation postfix explicitly and runs the Hold Fire and Weapons Free branches of `Core/SquadCommands.cs`. It also runs the passenger admission, invitation, confirmation and disconnected-owner checks from `TransportPassengers.cs`.

- `Fixture.cs` covers the original control checks, packet loss and ordering, ammunition updates, lease timeout, member succession and ferry handback.
- `Scenarios.cs` covers competing requests, retained assignments, observer privacy, rejected inputs, aircraft changes, crash survivors, late replicas, shared player IDs and revoked invitations. It checks standing fire orders across member changes, squad changes, another player taking the squad, handback and disconnect.
- `Shims.cs` supplies the virtual clock, separate replicas, packet queues, local players, inventory, movement and the surrounding vehicle and medical services. It records calls to clear queued triggers, cancel a prepared drone and wake the scheduler.

The human handoff scenarios begin with an approved pilot request. The AI scenarios start with an accepted activation receipt. They exercise the wait for replication and the subsequent soldier request. Actual Mirage delivery, Harmony patch installation, cockpit input, physical boarding, aircraft navigation and specialist weapon operation need separate game tests.
