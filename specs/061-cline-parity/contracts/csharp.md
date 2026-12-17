# Contract — C# 15 on .NET 11

**Scope**: every file under `src/` and `tests/`. This is the reviewer-facing copy of `plan.md` §3.4.

## The floor

| Property | Value | Where it comes from |
|---|---|---|
| Target framework | `net11.0` (newer allowed) | `src/Directory.Build.props`; `Directory.Build.targets` fails `SCA0001` below 11 |
| Language version | `preview` (C# 15) | `src/Directory.Build.props` |
| Async runtime feature | `runtime-async=on` | `src/Directory.Build.props` |
| Nullable | enabled, warnings are errors | `WarningsAsErrors=nullable` |
| Analyzers | `latest-recommended`, Sonar, PublicApiAnalyzers (Domain only) | props + project files |

Verified 2026-12-16 on SDK 11.0.101: `LangVersion=15` builds a `net11.0` project, and this repository reports
`preview`, `net11.0`, `latest-recommended`, `;runtime-async=on`.

## The rules

- **Language**: file-scoped namespaces, primary constructors for services, `record`/`record struct` for
  messages, `required` + `init`, collection expressions, pattern matching, target-typed `new`, raw string
  literals, `field`-backed properties where they remove a field, `nameof`.
- **Async**: no `async void`; no `.Result`, `.Wait()`, `GetAwaiter().GetResult()` outside a documented
  top-level entry; `CancellationToken` last and honoured; `ConfigureAwait(false)` in libraries;
  `IAsyncEnumerable` for streams; `Channel<T>` for queues.
- **Nullability**: `ArgumentNullException.ThrowIfNull`, `ArgumentException.ThrowIfNullOrWhiteSpace`,
  `ObjectDisposedException.ThrowIf`; `!` only with a comment and a test that proves the invariant.
- **Shape**: `sealed` by default, `readonly struct`, `init` over setters, `IReadOnlyList<T>` on the surface,
  `FrozenDictionary` for static lookups.
- **Performance**: `Span<char>`/`ArrayPool<char>` on the hot path, no LINQ in the frame loop, no
  `string.Format` in a loop, `[GeneratedRegex]`, `SearchValues<char>`, no boxing in the key path.
- **Platform**: `OperatingSystem.IsWindows()`/`IsLinux()`, never `#if WINDOWS`; P/Invoke only through
  `[LibraryImport]`, guarded and documented.
- **Reflection/AOT**: no `dynamic`, no `Activator.CreateInstance` in product code, no reflection outside
  `ArchitectureTests`; source-generated JSON.
- **Errors**: typed results for expected failures (the `ITool` pattern); exceptions only for programmer
  errors; no `catch (Exception)` without a rethrow or a typed report.

## Enforcement

| Rule | Mechanism |
|---|---|
| Ban list (`async void`, `.Result`, `.Wait()`, `Thread.Sleep`, `#if WINDOWS`, `dynamic`, `GC.Collect`, `NotImplementedException`) | `LanguageConventionTests` over `src/**/*.cs`, failing with `file:line uses <rule>` |
| Console confinement | `LanguageConventionTests.TheConsoleIsConfinedToTheFilesThatAlreadyOwnIt` over Domain, Application and Cli; the allow-list may only shrink |
| Layering, presenter namespace, observer port | `ArchitectureTests` via reflection over the built assemblies |
| Nullable, analyzers, zero warnings | The build |

A new exception is a line in the test's allow-list **with a reason beside it**, not a `#pragma` in the file
it hides.

## API snapshots

Only `SharpCoreAgent.Domain` ships `PublicAPI.Shipped.txt`/`PublicAPI.Unshipped.txt`. The other assemblies
are deliberately excluded — their surfaces churn while the loop and the surfaces are being shaped — so a new
public presenter type does not need a snapshot entry. That decision is recorded in the Domain project file
and is not changed by this program.
