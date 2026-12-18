# Network Tank Arena - Physical Bouncing Projectiles

## Overview
This project extends the Network Tank Arena starter project by replacing constantly updated kinematic projectiles with server-authoritative physical projectiles that bounce off arena walls and obstacles.

The project focused on improving projectile movement and introducing physical bounces:
Problem: The baseline projectile relies on continuous `NetworkTransform` replication (`23 B` position updates every few ticks per active projectile). Under latency, jitter, and packet loss, these updates clump or drop, making projectiles have choppy movement on clients and early visual despawns before reaching walls or targets.
Solution: Replaced constant transform updates with one-time spawn replication (`initialPosition` and `initialVelocity` using `NetworkVariables`) paired with local physics simulation on clients.

---

## How to Run & Test
1. Open the project in Unity and load `Assets/Scenes/SampleScene.unity`.
2. Start two instances using Multiplayer Play Mode
5. Testing Bad Network Conditions:
   Enable the `Network Simulator` GameObject in `SampleScene.unity` using `NetworkTest` asset:
     Packet Delay: `100 ms`
     Packet Jitter: `25 ms`
     Packet Loss: `5%`

---

## Authority & Ownership
Server-Authoritative Physics: The server owns all `NetworkProjectile` instances (`Ownership = Server`), validates incoming `RequestFireRpc` calls (`ServerFireRequest` sequence checks + `WeaponCooldown`), simulates authoritative `Rigidbody` collisions, counts wall bounces, and applies damage via `IDamageable` (`NetworkDamageTestTarget`).
Client Simulation: Client receives the spawned `NetworkProjectile` and runs a local, visual-only `Rigidbody` simulation (`clientside = true`). Client never applies damage locally and never despawns networked projectiles themselves. Cleanup is driven by the server calling `NetworkObject.Despawn(true)`.

Removed `NetworkTransform` from `PhysicalProjectile`: Eliminates per-tick `23 Byte` position packets while projectiles are moving.
The server writes `initialPosition` and `initialVelocity` to `NetworkVariables` in `OnNetworkSpawn()`, and the client initializes its local `Rigidbody` velocity from those values.

---

### Testing was conducted with a Host and Client using Unity's Network Profiler and the Network Simulator (`100 ms` delay, `25 ms` jitter, `5%` packet loss).

## Baseline tests
## Ideal Conditions
* Host:
-Projectile appears immediately and moves smoothly
-Tank movement is smooth
* Client:
-Projectile appears pretty much on click but there is noticeable delay before it moves
-Tank movement appears as if it were at a lower framerate
-Projectiles disappear before they hit a wall or target

* Profiler:
-Baseline of constant rpc updates at 33B every 8 frames or so with less frequent timesync. 
-On fire, there is a message sent from client to request fire at 22B, next frame host sends message about created projectile at 81B,
then there are constant network transform message updates every few frames at 23B until object destroy message.

## Bad Connection. 100ms delay, 25ms jitter, 5% packet loss
* Host:
-Host tank behaves same as under ideal conditions as expected, the client tank appears a bit laggy for the host but nothing that bad.
* Client:
-Jittery tank and turret movement. Very noticeable input lag. Turret often gets "stuck".
-Projectiles can be shot with a big delay, movement is very choppy and jumpy, projectiles can go at a different angle than turret is pointing.

## Profiler:
-Traffic looks kind of similar but multiple messages come at the same time rather than at intervals. Fire request from client happens many frames before an object spawn message.
-In general messages look quite messy at closer inspection.

## Physical Projectile Test
* Ideal Conditions
* Host: Projectile appears on click and moves smoothly
* Client: Very similar experience to host. Projectile moves smoothly and appears on click without any split second freeze. Only issue is that the projectile sometimes bounces off walls or targets before disappearing but definitely better than before where it would just disappear before hitting anything.
* Profiler: Message sizes are the same but we save some network traffic by not having the projectiles sending network transform constantly. We also introduced bouncing without adding any
additional traffic.

## Bad Connection
* Host: Nothing much to add. No differences observed compared to ideal.
* Client: Projectiles sometimes bounce for longer than before dying. There isn't much delay when host shoots. Projectiles still move smoothly. Still some input lag but overall much better experience
* Profiler: No messages to clump up since we now simulate visuals on the clientside. Less traffic might also improve other gameplay areas?

---

## Trade-offs & Remaining Limitations
* Visual vs. Authoritative Despawn Lag: Because the client spawns the projectile with latency (~100 ms) after the server and receives the `DestroyObjectMessage` ~100 ms after the server registers a hit, the client's local projectile can occasionally appear to take an extra bounce off a wall or target before disappearing.
* Dynamic Obstacles: Static arena walls produce deterministic bounces on both server and client, but if a projectile collides with a moving tank whose replicated position is slightly delayed on the client, the client's visual bounce angle can diverge slightly from the server's authoritative path.
* Potential Future Improvements: Stepping the projectile ahead on client's side by using one way trip time, ie latency, from (`NetworkManager.NetworkTimeSystem`) to match servers projectile more closely. Syncing projectiles on hit to keep traffic low while keeping projectiles going in the same direction and potentially minimising late deaths.

