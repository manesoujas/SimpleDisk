---
name: flutter
description: Use when building or changing Flutter or Dart apps (mobile, desktop, web), covering project structure, state management (Riverpod, Bloc, Provider), navigation, widget and golden tests, performance, platform channels, Firebase, flavors, analysis and release builds.
---

# Flutter and Dart

## Project structure (feature-first)
```
lib/
  main.dart                # bootstrap only: runApp(ProviderScope(child: App()))
  app/                     # App widget, router, theme
  features/<feature>/
    data/                  # repositories, API/DB clients, DTOs
    domain/                # models, pure business logic (no Flutter imports)
    presentation/          # screens, widgets, controllers/notifiers
  core/                    # shared utilities, errors, constants
test/
  unit/                    # pure Dart logic
  widget/                  # widget tests
integration_test/          # on-device flows
```
Keep `domain/` free of Flutter imports so it is fast to unit-test.

## State management: pick one and stay consistent
| Need | Use |
|------|-----|
| Most apps, testable, compile-safe | **Riverpod** (`flutter_riverpod`, `Notifier`/`AsyncNotifier`) |
| Strict event → state flows, larger teams | **Bloc / Cubit** |
| Small apps, already in use | Provider + `ChangeNotifier` |
| Local, single-widget UI state | `StatefulWidget` / `ValueNotifier` |

Never call APIs from `build()`. Load in a notifier or controller and show `AsyncValue` loading, error and data states.

## Widgets and performance
- Use `const` constructors wherever possible, since they skip rebuilds. Split big `build()` methods into small widgets rather than helper methods.
- Use `ListView.builder` / `SliverList` for long lists, never a `Column` of hundreds of children. Give reorderable items stable `Key`s.
- Keep heavy work off the UI isolate (`compute()` / `Isolate.run`). Cache and size images (`cacheWidth`).
- Profile in **profile mode** with DevTools (frame chart, rebuild counts). Debug mode is not representative.
- Dispose controllers, streams and `AnimationController`s. Lints `cancel_subscriptions` and `close_sinks` catch leaks.
- Handle `async` gaps: check `if (!context.mounted) return;` before using `context` after an `await`.

## Navigation and platform
- Use `go_router` for declarative routes, deep links and redirects (auth guards).
- Respect `SafeArea`, text scaling (`MediaQuery.textScaler`), dark mode and RTL. Test at 1.0× and 2.0× text scale.
- Use platform channels / FFI only behind an interface. For desktop (Windows), test the packaged build, not just `flutter run`.

## Data and security
- Use `dio` or `http` with timeouts and a single API client. Map errors into typed failures.
- Store secrets in `flutter_secure_storage`, never `shared_preferences`. Anything shipped in the app binary is public.
- Firebase: initialise once in `main()`, and keep keys in `firebase_options.dart` (they are not secrets, but lock down security rules).

## Testing
- **Unit:** `test()` for domain logic and notifiers (Riverpod: `ProviderContainer` with overrides).
- **Widget:** `testWidgets` + `pumpWidget` + `find.byType/text/key` + `tester.tap` + `pumpAndSettle`. Wrap in the same `MaterialApp`/theme as the app.
- **Golden:** `matchesGoldenFile` for key screens. Regenerate only on purpose (`flutter test --update-goldens`) and review the diff.
- **Integration:** `integration_test/` on a real device or emulator for critical flows.
- Mock at boundaries with fake repositories (or `mocktail`). Don't mock widgets.
- Run with `node .agents/sd/sd.mjs test --scope widget -- flutter test`; sd parses the `+N -M` summary.

## Quality gates
`flutter analyze` (zero issues), `dart format --output=none --set-exit-if-changed lib test`, `flutter test`.
For web builds, `flutter run -d web-server --web-port 8080`, then `sd shot http://localhost:8080` for screenshots at 3 widths.

## Release
Use flavors (dev/staging/prod) with `--dart-define` or `--dart-define-from-file` for config. Build in CI with obfuscation and split debug info (`--obfuscate --split-debug-info=build/symbols`), and keep the symbols for crash reports. Bump `version: x.y.z+build` in `pubspec.yaml` for every store release.
