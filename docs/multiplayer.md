# Online play

Two people on two machines play a match over Epic Online Services, on any mix of Windows, macOS and Linux. One opens a match and gets a code of five letters and figures, the other enters it.

## How a match is played
Both machines run the whole match. Only commands travel, eight bytes per tick, so there is no server to pay for and no player positions to correct.

1. A local command takes effect 4 ticks (33 ms) later and is sent at once. This hides most of the distance to the opponent.
2. Until the opponent's command for a tick arrives, the match assumes that he goes on doing what he did last.
3. If the real command differs, the match returns to the last tick both sides know and plays forward to the present again, within the same frame. At about 9 µs a tick, the longest replay of 48 ticks costs less than half a millisecond.
4. Every packet repeats all commands the other side has not confirmed. Lost and reordered packets need no other handling.
5. Whoever runs ahead skips the odd tick, so that both guess equally far.
6. Every 120 ticks the two compare checksums of the settled match. A difference ends it as `Desynced` on both sides, and each saves a `Recording`: seed, line-ups, all commands, its checksums and the tick. The game puts it in its data folder as `desync-*.match`, and `dotnet run -c Release --project tools/Lab -- replay FILE` plays the match again and says which machine went wrong.
7. If the opponent is silent for 6 seconds or leaves, the computer takes over his team.

This works only because the same setup and commands give the same match on every processor. CI checks that on x64 and ARM64, with and without AVX2. The Mac workflow, run by hand, checks it on Apple's processors.

The tests in `src/FootballSim.Tests/Netplay.cs` play over a simulated line with delay, jitter, reordering and up to 25 % loss.

## Agreeing on a match
Before a match both sit in a `Room`. Each repeats ten times a second what holds for him: the protocol number, his line-up (eleven players with their stats, places and roles), whether he is ready, and for the host how long a half takes. Every change has a number, and each side says which number it heard last, so that nobody is taken to agree with something that no longer holds. Being ready locks a line-up. It can be taken back until the other one is ready too.

When both are ready, and the guest has confirmed the last word of the host, the host sends `Hello`: seed, half length, levels and both line-ups. The guest plays it only if it is exactly what the two have agreed on. A line-up counts only if every player is in this copy's `Squads.txt` with the same stats. Otherwise the match is refused.

## What the game does
| Part | Local match | Online match |
|---|---|---|
| Tick | `Match.Step(home, away)` | `Netplay.Advance(command)`, once per tick of real time |
| Picture, input, camera | the match | `World`, which may correct itself |
| Score, cards, whistle, crowd | the match's incidents | `Settled`, so that no goal is announced and then taken back |
| Sound of a kick | at the contact | at the contact in `World`, once, even if a correction moves it by a few ticks |
| Pause | stops the match | opens the menu while play goes on |
| Skipping a scene | either button | both have to press it |
| Player positions after a correction | none | the drawn position slides to the new one within a tenth of a second |

When the match goes back to a tick, `Netplay.Returned` says so, and `Netplay.Played` follows for every tick played again. `Tape.Rewind` then puts the recorder back to what it knew after that tick, and it records the ticks anew. The scenario `Networked` checks that the tape ends up the same, picture for picture, as that of a match without corrections.

Whoever cancels can start again at once, while the service is still busy with what was called off. `Lobby` in the Core therefore numbers its attempts: an answer to an older one changes nothing, and a lobby that it brings is given back. `SlowLobbies` is a service for tests that answers late and in any order.

`Online` in the Godot project leads from the menu to the match: it signs in, opens or looks for a lobby, and keeps the `Room` until the match begins. If the friend leaves the room, the host's lobby stays open under the same code. After the match the same two can go back to the room.

## Epic Online Services
- **Identity**: a device ID that Epic makes up. No account, no name, no personal data.
- **Lobby**: two members, found by the code and by `Netplay.Protocol`, so that two versions never meet. The line-ups follow in the first packets.
- **Transport**: P2P with unreliable, unordered packets of at most 1,170 bytes on one socket, always over Epic's relays, which keep the players' addresses from each other. The line from `EpicPlayer` drops packets from anyone but the other member.
- **Keys**: a build takes the five EOS values from the environment (`src/FootballSim.Online/FootballSim.Online.csproj`). They are inside the game that ships, as Epic intends, but never in the repository. The client uses the policy Peer2Peer, which allows no more than a player needs.
- **SDK**: `tools/sdk.py` fetches it from a private repository to `build/eos`. Its licence allows it only inside the finished game. Without it everything else still builds, and the menu says that there is no online play.

The workflow `epic.yml` checks all this between two runners: with `matches=0` that they meet, send data and can call a match off at any moment, otherwise that they play so many whole matches, every fourth on a poor line, and that the host plays on when the guest vanishes.

## Limits
- Each machine knows the whole match, so a changed client could read it. It cannot change it without a desync.
- Two players only. More per side needs a command per person in `Match.Step`, which today takes one per team.
- Nothing in a packet is trusted: what is malformed, or lies about the time, is dropped. An opponent can still end the match, by leaving or by not playing by the rules.
- Matches between versions are refused, since any change to gameplay changes results.
