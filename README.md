# Football Kick Off

Football Kick Off is an 11-a-side football game for Windows, macOS and Linux with the controls and the presentation of a television match: walk-out, line-ups, replays from several angles, cards, statistics and a stadium that reacts. Play the computer at four levels or a friend, on the same machine or online, over halves of 3, 4, 5 or 6 minutes. Under the picture runs a deterministic simulation at 120 steps a second, in which every pass, shot, tackle and save is a timed physical contact with a ball that drags, spins, bounces and rolls as measured ones do.

![A match in progress](docs/match.jpg)

docs/guide.md is what players get with the game: how to start it, the controls, online play and their data.

## Development

The clubs are in src/FootballSim.Core/Squads.txt, which explains itself.

You need the .NET SDK 11.0.101, Godot 4.8 .NET and, to export, its Mono templates.

~~~sh
dotnet test --project src/FootballSim.Tests -c Release
dotnet build godot/FootballKickOff.csproj
godot --headless --path godot --import
godot --path godot
~~~

AGENTS.md describes the layout, the rules of the code, the checks and the asset pipeline. docs/multiplayer.md describes online play. It needs Epic's SDK and keys, without which the game builds all the same.

## Releases

The workflow Build tests the simulation, plays the game, exports it for Windows, macOS and Linux, packs it and tries the packages, on every push to main that changes the game. Publish releases the packages of such a run in a public repository of their own, never a build from somewhere else.

1. Set config/version in godot/project.godot, bring CHANGELOG.md up to date and push to main. Write down the ID of the run of Build once it has passed.
2. Start Mac with that ID, and Epic with that ID and 20 matches. Mac runners can queue for hours.
3. Write releases/vVERSION.md with the sections What is new, Never tried and Known limits. releases/README.md is the front page of the public repository.
4. Start Publish with the ID, first without publishing. It checks that nothing but notes and tools has changed since the tested build, and that every package is whole and has online play and all licences in it.
5. Start it again with publishing. It uploads the packages with their SHA-256 and downloads them once more like anybody else. A version that is out is never replaced.

The packages wait on GitHub for three days, sealed with EOS_SDK_TOKEN because the game holds the keys for online play. Publish needs the variable RELEASES_REPO, the name of the public repository, and the secret RELEASES_TOKEN, a token that may write its contents.

## Rights

Copyright 2026. All rights reserved: see LICENSE.txt. CREDITS.txt lists the work of others in the game and its licences.
