---
name: polyglot
description: Use when working in a language, framework or toolchain you have not seen in this project before, or when you need the idiomatic conventions and default tools of a language (TypeScript, Python, Go, Rust, Java, Kotlin, C#, Swift, Dart, PHP, Ruby, C/C++). Provides a fast ramp-up protocol and idiom cheat-sheets.
---

# Polyglot Ramp-Up

## Protocol for an unfamiliar stack
1. **Read the manifests and configs** (lockfile, linter, formatter, tsconfig/pyproject, CI). They encode
   the house rules.
2. **Find 3 exemplary files** for the kind of change you are making and mirror them.
3. **Look up current official docs** for the exact versions in the lockfile (use context7 or the docs
   MCP if available). APIs drift between major versions, so never rely on memory for version-specific
   APIs.
4. **Run the existing tests first** so you know the baseline before changing anything.
5. Record stack quirks in `LEARNINGS.md`.

## Idioms and default tooling
| Language | Idioms | Tooling |
|----------|--------|---------|
| **TypeScript** | `strict: true`, discriminated unions, `unknown` over `any`, `as const`, prefer type inference inside and explicit types at exports, ESM | pnpm/npm, Vitest, ESLint (flat config) or Biome, Prettier, tsx |
| **Python** | Type hints everywhere, dataclasses/pydantic, context managers, generators, `pathlib`, f-strings, EAFP | **uv**, ruff (lint and format), mypy/pyright, pytest |
| **Go** | Errors are values (`if err != nil`, wrap with `%w`), small interfaces defined by the consumer, `context.Context` first, no global state, table-driven tests | `go test -race`, golangci-lint, `go vet`, gofmt |
| **Rust** | Ownership and borrowing, `Result` with `?`, `thiserror` (libs) / `anyhow` (apps), iterators, no `unwrap` in library code | cargo, clippy (`-D warnings`), rustfmt, cargo-nextest |
| **Java** | Records, sealed interfaces, Optional for returns (not fields), immutability, streams in moderation | Gradle/Maven, JUnit 5, Spotless, Error Prone |
| **Kotlin** | Null safety, data/sealed classes, coroutines with structured concurrency, extension functions in moderation | Gradle KTS, ktlint/detekt, Kotest/JUnit |
| **C#** | Nullable reference types on, records, async/await all the way, LINQ, DI | dotnet CLI, xUnit, analyzers, `dotnet format` |
| **Swift** | Value types, protocols, `async/await` and actors, `Result`, SwiftUI state ownership | SwiftPM, XCTest/Swift Testing, SwiftLint |
| **Dart/Flutter** | Null safety, immutable widgets, `const` constructors, Riverpod/Bloc | `flutter test`, `dart analyze`, `dart format` |
| **PHP** | `declare(strict_types=1)`, typed properties, PSR-12, Composer autoload | PHPUnit/Pest, PHPStan/Psalm, Laravel/Symfony conventions |
| **Ruby** | Small methods, blocks, duck typing with tests, Rails conventions over configuration | Bundler, RSpec/Minitest, RuboCop |
| **C/C++** | RAII (C++), smart pointers, no raw `new`, bounds safety, `const` correctness | CMake, sanitizers (ASan/UBSan), clang-tidy, clang-format, GoogleTest/Catch2 |

## Universal rules across languages
- Follow the formatter. Never hand-format against it.
- Turn on the strictest type and lint level the project tolerates, and don't weaken the existing ones.
- Use the language's standard error-handling idiom, and never swallow errors.
- Prefer the standard library, then well-maintained popular packages, then writing it yourself.
