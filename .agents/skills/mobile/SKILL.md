---
name: mobile
description: Use when building or changing mobile apps with React Native/Expo, Flutter, SwiftUI/iOS or Kotlin/Jetpack Compose/Android. Covers architecture, navigation, offline-first data, performance, platform guidelines, testing and store release.
---

# Mobile Engineering

## Choosing a stack
| Situation | Choice |
|-----------|--------|
| A JS/TS team, sharing logic with the web | **React Native + Expo** (Expo Router, EAS Build/Update) |
| Pixel-perfect custom UI on both platforms, a Dart-friendly team | **Flutter** |
| Deep platform integration, top performance, a single platform | **SwiftUI** (iOS) / **Jetpack Compose** (Android) |
| Shared business logic, native UI | Kotlin Multiplatform |

## Architecture
- Unidirectional data flow: UI → intent/action → state holder (ViewModel, store, Bloc/Riverpod) → UI.
- Keep platform APIs (camera, notifications, storage) behind interfaces so they can be tested.
- **Offline-first** where users expect it: a local DB (SQLite/Room/Core Data/WatermelonDB/Drift) as
  the source of truth, a sync queue with retries, and conflict resolution (last-write-wins or
  field-merge). Show sync state in the UI.

## Platform realities
- The app can be killed at any time. Persist critical state, and restore navigation and form drafts.
- The network is flaky: handle timeouts, retries and offline mode. Never block the UI thread on I/O.
- Permissions: ask in context, just in time, with an explanation, and degrade gracefully on denial.
- Follow the Apple HIG and Material 3 conventions (navigation patterns, back behaviour, safe areas,
  dynamic type).
- Deep links and universal/app links are tested on cold start and warm start.

## Performance
- Target 60/120 fps. Avoid re-rendering long lists (FlashList/FlatList with stable keys, `LazyColumn`,
  `ListView.builder`).
- Keep heavy work off the main/JS thread (Reanimated worklets, coroutines, isolates). Optimise images
  (size, cache).
- Watch startup time (lazy-load screens, defer SDK initialisation) and app size (strip unused assets, use
  App Bundles).

## Security
Secure storage for tokens (Keychain/Keystore, `expo-secure-store`), never AsyncStorage or
SharedPreferences for secrets. Certificate pinning only with a rotation plan. No secrets in the bundle:
anything shipped in the app is public.

## Testing
- Unit tests for state and logic (Jest, XCTest, JUnit, flutter_test).
- Component/UI tests (React Native Testing Library, Compose testing, widget tests).
- E2E on real devices or emulators with **Maestro** (cross-platform) or Detox, XCUITest or Espresso.
- Test on a low-end Android device and on the smallest supported iPhone, with large dynamic-type sizes.

## Release
CI builds signed artefacts (EAS, Fastlane). Staged rollouts (Play) and phased releases (App Store).
Crash reporting (Sentry/Crashlytics) with source maps or dSYMs uploaded. OTA updates (EAS Update) only
for JS/asset changes, within store rules. Keep the minimum supported OS version policy documented in an
ADR.
