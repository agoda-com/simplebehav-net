# Agent instructions

Read [docs/design.md](docs/design.md) before changing this repository. That page is the design: what the library includes, how a scenario is built, how the library is tested, and how the polyglot DSL stays feature-equivalent.

## Contribution

1. Read `docs/design.md` first.
2. Keep the Given / When / Then chain feature-equivalent in C#, Kotlin, and TypeScript.
3. Put polyglot support in the DSL. Living documentation, patch coverage, stub generation, and Confluence publishing stay C# tooling in `LivingDoc/dotnet/SimpleBehav.SpecGen`.
4. When adding a DSL feature, implement it in `DSL/dotnet`, `DSL/kotlin`, and `DSL/typescript`, cover each language with tests, and check the DSL language patch status.
5. Follow the existing artifact formats: `bundle.json`, `cucumber.json`, and suite `index.html`.

## Layout

| Path | Role |
|---|---|
| `DSL/dotnet`, `DSL/kotlin`, `DSL/typescript` | Polyglot DSL |
| `DSL/dotnet/SimpleBehav.Polyglot` | Reads the chain from `.cs`, `.kt`, and `.ts` |
| `Playwright/` | Browser adapters |
| `Ktor/kotlin` | Kotlin host adapter |
| `LivingDoc/dotnet/SimpleBehav.SpecGen` | C# tooling: living docs, patch coverage, stubs, Confluence |
| `tests/SimpleBehav.Tests` | .NET unit and acceptance tests |
| `.agents/skills/` | Skills for turning flow notes into scenarios |

## Checks

```
dotnet test SimpleBehav.sln
(cd kotlin && ./gradlew test --no-daemon && ./gradlew :simplebehav-playwright:browserTest --no-daemon)
(cd DSL/typescript && npm install && npm run build && npm test)
(cd Playwright/typescript && npm install && npx tsc --noEmit && npm run test:browser)
```

Patch coverage, when the change touches instrumentable source:

```
dotnet test --collect:"XPlat Code Coverage" --results-directory TestResults
(cd kotlin && ./gradlew :koverXmlReport)
(cd DSL/typescript && npm run test:coverage)
(cd Playwright/typescript && npm run test:coverage)
simplebehav-gen --patch-coverage --coverage coverage-in --out coverage-report
```

## Further reading

- [README](README.md) — usage, living docs, and patch coverage
- [docs/why.md](docs/why.md) — why the library exists
- [docs/glossary.md](docs/glossary.md) — terms used in the docs
- [docs/skills/README.md](docs/skills/README.md) — skills that ship with the library
