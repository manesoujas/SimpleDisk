---
name: game-development
description: Use when building games or interactive simulations with Godot, Unity, Unreal, Phaser, PixiJS, Three.js/Babylon.js, Bevy or raw canvas/WebGL. Covers the game loop, architecture (ECS, scenes, state machines), physics, input, assets, performance, multiplayer netcode and playtesting.
---

# Game Development

## Choosing an engine
| Goal | Choice |
|------|--------|
| 2D/3D indie, open source, fast iteration | **Godot 4** (GDScript or C#) |
| Broad platform reach, large asset store, mobile and console | **Unity** (C#) |
| High-end 3D | **Unreal** (C++/Blueprints) |
| Browser 2D | **Phaser**, PixiJS (rendering only), or canvas for tiny games |
| Browser 3D | **Three.js** or Babylon.js. React Three Fiber in React apps |
| Rust, data-oriented | Bevy (ECS) |

## Core loop
- **Fixed timestep for simulation** (for example 60 Hz physics), with rendering interpolated at display
  rate. Never tie game speed to frame rate. Multiply by `delta` and clamp huge deltas after tab-switch
  or breakpoints.
- Input: sample per frame into an action map ("jump", "move_x") instead of raw keys, so remapping,
  gamepads and touch come almost free.
- Use deterministic randomness (seeded RNG) for replays, tests and lockstep multiplayer.

## Architecture
- Use **state machines** for game flow (menu → playing → paused → game over) and for entity behaviour.
  They prevent most "impossible state" bugs.
- Composition over deep inheritance. ECS (Bevy, Flecs) or engine components/nodes.
- Use an event bus or signals to decouple systems (score UI listens to "enemy_died").
- Keep data-driven content (levels, stats, waves) in data files so designers can tune without code.

## Performance
Budget about 16.6 ms per frame at 60 fps. Profile with the engine profiler or the browser Performance
panel. Use object pooling for bullets and particles (allocation causes GC stutters), sprite atlases and
texture compression, batched draw calls, instancing, culling, LOD, and spatial partitioning (grids,
quadtrees) for collisions. Keep the hot loop allocation-free in JS and C#.

## Multiplayer
Use an **authoritative server** and never trust the client. Use client-side prediction plus server
reconciliation for responsiveness, and interpolation for remote entities. Send inputs, not state, for
lockstep games. Use UDP or WebRTC data channels, or WebSockets for casual games. Plan for 100–200 ms
latency and packet loss from day one. Retrofitting netcode is a rewrite.

## Assets and legal
Use only assets you own or have licensed (CC0, purchased, made yourself), and track licences in
`docs/ASSETS.md`. Make **original** characters, names, art and music. Don't clone an existing game's
identity.

## Testing and playtesting
Unit-test pure systems (damage formulas, inventory, save/load, procedural generation with fixed seeds).
Use automated smoke tests that boot each scene. Playtest early and often with people who aren't you:
watch silently, note where they get confused, and log findings in the session log. Feel ("juice") is
tuned by iteration, not specification.
