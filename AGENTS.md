# Kick Off
Run `dotnet build -c Release` and `dotnet test -c Release --logger "console;verbosity=detailed"` at the root with .NET SDK 11.0.101. Keep the 120 Hz rules, seeded randomness and metre/second math in src/FootballSim.Core independent of Godot. Preserve src/FootballSim.Tests contracts. Directory.Build.targets stages GLB fixtures under .build. The network contract lives in tools/network.

Use Godot 4.8 .NET. Keep presentation, camera, HUD, device input and audio in godot/. Run `dotnet build godot/FootballKickOff.csproj`, `godot --headless --path godot --import` and `godot --headless --path godot -- --smoke` and `godot --headless --path godot -- --scenarios` (deterministic gameplay-driven animation checks in godot/Scenarios.cs). Verify the Windows export separately. Rebuild venue GLBs with `blender --background --python tools/blender/generate_all.py`. Rebuild the five skinned footballers, Blender files and godot/Moves.cs with `blender --background --factory-startup --python tools/blender/footballer.py -- squad`. Commit Godot import settings and UID files, exclude .godot caches and build outputs. Keep automated release cleanup restricted to this workflow's own releases.

## Main branch
Merge finished work into main locally and push main directly. Do not open a pull request unless the user asks for one.
