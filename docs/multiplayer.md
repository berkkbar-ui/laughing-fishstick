# Online play

The next major update is a match between two machines over Epic Online Services. The simulation, the protocol and its tests exist. The Epic SDK, the lobby and the menus do not.

## How a match is played
Both machines run the whole match. Only commands travel, eight bytes per tick, so there is no server to pay for and no player positions to correct.

1. A local command takes effect 4 ticks (33 ms) later and is sent at once. This hides most of the distance to the opponent.
2. Until the opponent's command for a tick arrives, the match assumes that he goes on doing what he did last.
3. If the real command differs, the match returns to the last tick both sides know and plays forward to the present again, within the same frame. At about 9 µs a tick, the longest replay of 48 ticks costs less than half a millisecond.
4. Every packet repeats all commands the other side has not confirmed. Lost and reordered packets need no other handling.
5. Whoever runs ahead skips the odd tick, so that both guess equally far.
6. Every 120 ticks the two compare checksums of the settled match. A difference ends it as `Desynced`.
7. If the opponent is silent for 6 seconds or leaves, the computer takes over his team.

This works only because the same setup and commands give the same match on every processor. CI checks that on x64 and ARM64, with and without AVX2. The Mac workflow, run by hand, checks it on Apple's processors.

The tests in `src/FootballSim.Tests/Netplay.cs` play over a simulated line with delay, jitter, reordering and up to 25 % loss.

## Agreeing on a match
The guest opens with `Join`: the protocol number and his line-up, which is eleven players with their stats, places and roles. The host answers with `Hello`: seed, half length, levels and both line-ups. The match begins when both have it. A line-up counts only if every player is in this copy's `Squads.txt` with the same stats. Otherwise the match is refused.

## What the game has to do
| Part | Local match | Online match |
|---|---|---|
| Tick | `Match.Step(home, away)` | `Netplay.Advance(command)`, once per tick of real time |
| Picture, input, camera | the match | `World`, which may correct itself |
| Score, cards, replays, commentary | the match's incidents | `Settled`, so that no goal is announced and then taken back |
| Sound of a kick | at the contact | at the contact in `World`. Replayed ticks raise no events |
| Pause | stops the match | opens the menu while play goes on |
| Player positions after a correction | none | the drawn position eases to the new one over about 0.1 s |

`Tape` records from `World` today. For online play it must overwrite the ticks after a rollback.

## Epic Online Services
- **Identity**: Connect with a device ID first, Epic account login later. The game stores no password and no personal data.
- **Lobby**: two members. Attributes hold the protocol number and half length. The line-ups follow in the first packets. Search only for the same `Netplay.Protocol`.
- **Transport**: P2P with unreliable, unordered packets, on one socket. An `EpicChannel` implements `IChannel`: `Send` wraps `SendPacket`, `Receive` wraps `ReceivePacket` and drops packets from anyone but the lobby's other member. Packets stay below 1,170 bytes. Allow relays, which also keep players' addresses private.
- **Result**: both sides report the settled score with its checksum. A result counts only when they agree.
- **Keys**: product, sandbox, deployment and client IDs come from the developer portal. They are read from a file that is not in the repository. The client policy grants only lobbies, P2P and Connect.

## Limits
- Each machine knows the whole match, so a changed client could read it. It cannot change it without a desync.
- Two players only. More per side needs a command per person in `Match.Step`, which today takes one per team.
- Matches between versions are refused, since any change to gameplay changes results.

## Order of work
1. `EpicChannel`, login and lobby, with two copies on one machine.
2. `Game` drives `Netplay`. Presentation reads `World` and `Settled` as in the table.
3. Menus: invite, join, connection quality, opponent left.
4. Tests on real lines at 50, 100 and 200 ms.
