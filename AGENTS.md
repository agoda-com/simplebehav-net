# Agent guide — SimpleBehav

How to work in this repo. Prefer this file over improvising a Cucumber/feature-file workflow.

## Repository layout (capability-first)

Product capabilities are the top-level folders; each language is a subfolder:

```text
DSL/{dotnet,kotlin,typescript}           core Given / When / Then DSL
Playwright/{dotnet,kotlin,typescript}    browser adapter
Ktor/kotlin                              Kotlin host adapter
LivingDoc/dotnet                         simplebehav-gen (reads .cs / .kt / .ts)
tests/SimpleBehav.Tests                  .NET demo / acceptance scenarios
kotlin/                                  Gradle build root only (points at */kotlin)
SimpleBehav.sln                          .NET build root
.agents/skills/                          agent skills (specs-to-tests, …)
```

Do **not** treat `kotlin/` as library source — source lives under `DSL/kotlin`, `Playwright/kotlin`, `Ktor/kotlin`.  
Do **not** write generated sites into `livingdoc/` on macOS — that collides with `LivingDoc/` (case-insensitive FS). Use `_site/` or `out/`.

Build entrypoints:

| Language | Command |
|---|---|
| .NET | `dotnet build SimpleBehav.sln` / `dotnet test SimpleBehav.sln` |
| Kotlin | `cd kotlin && ./gradlew test` |
| TypeScript | `cd DSL/typescript && npm test` (and Playwright package similarly) |

Living doc (after a test run that wrote `artifacts/`):

```bash
dotnet run --project LivingDoc/dotnet/SimpleBehav.SpecGen -- \
  --livingdoc tests/SimpleBehav.Tests --out _site/<branch> \
  --reports artifacts/SimpleBehav.Tests --results artifacts
```

CI publishes that tree to GitHub Pages under `/{branch}/`.  
GitLab consumers include [`ci/livingdoc.yml`](ci/livingdoc.yml) (hidden-job template; `extends` `.simplebehav_livingdoc` / `.simplebehav_pages`) → Pages under `/latest/`, `/mr-<iid>/`, or `/commit-<sha>/`.

---

## Writing and revising scenarios

### 1. No comments for intent — put it in the chain

Do **not** explain behavior in `//` or `/* */` comments. The framework’s labels **are** the spec. Living doc and agents read those strings.

First pass: declarative labels with stubs that **compile and throw** until implemented. In C#, labels hang on `Setup.Create` / `When` / `Then` (there is no `Given(string, lambda)` overload):

```csharp
await Scenario()
    .Given(Setup.Create("checkout is ready", () => throw new NotImplementedException()))
    .When<CheckoutPage>("user places the order", _ => throw new NotImplementedException())
    .Then("order confirmation is shown", See.OrderConfirmationShown)
    .And("order number is shown", See.OrderNumberShown);

// See.OrderConfirmationShown / See.OrderNumberShown → throw new NotImplementedException() for now
```

Shared building blocks (preferred once a label repeats) — same rule, throw until filled:

```csharp
public static ISetup CheckoutReady =>
    Setup.Create("checkout is ready", () => throw new NotImplementedException());

public static partial class See
{
    public static IAssertion OrderConfirmationShown => throw new NotImplementedException();
}
```

Kotlin / TypeScript: same idea — **label in the chain**, body throws / rejects; never put the spec only in a comment.

Wrong:

```csharp
// User submits a valid card and should see confirmation
await Scenario().Given(Pages.Checkout).When(...).Then(...);
```

Right: the Given / When / Then strings (or `Setup.Create` / `See.*` labels) carry that meaning.

Use [`.agents/skills/specs-to-tests`](.agents/skills/specs-to-tests/SKILL.md) when generating a whole feature’s stubs.

### 2. Then implement against those labels

Fill in page objects, setups, and assertions **without changing** the business meaning of the labels unless the product behavior changed. Keep **one `When`** (user-observable action). Preconditions stay in `Given`; outcomes in `Then` / `And`.

### 3. Revise from `git diff` using system-declarative language

When product or test code changes:

1. Run `git diff` (and `git diff main...HEAD` on a branch) to find **which paths** and behaviors moved.
2. Update or add scenarios for those paths only.
3. Describe the system, not the test driver:

| Step | Say | Avoid |
|---|---|---|
| **Given** | State the system is in (business or tech) | “open browser”, “wait for spinner” |
| **When** | Event that changes that state | Multi-step UI recipes as separate Whens |
| **Then** | Observable outcome / new state | Internal private-field checks |

Business phrasing is preferred when the audience is product; technical phrasing is OK when the subject is an API, session, or experiment flag — still **state → event → outcome**, never click-scripts as the spec.

Example revision target:

```csharp
await Scenario()
    .Given("partner session has an expired security token")
    .When("partner opens a protected YCS page")
    .Then("partner is on the login page");
```

not “Given I call Server.TransferRequest then click…”.

---

## Skills

| Skill | Use when |
|---|---|
| [`.agents/skills/specs-to-tests`](.agents/skills/specs-to-tests/SKILL.md) | Turn prose / tickets / shallow Gherkin into SimpleBehav stubs |
| [`.agents/skills/imperative-to-gherkin`](.agents/skills/imperative-to-gherkin/SKILL.md) | Need declarative Gherkin only (no C# yet) |

Prefer `specs-to-tests` for this codebase.

---

## Hard rules

- Capability-first paths; language build roots stay where they are (`SimpleBehav.sln`, `kotlin/`, npm packages).
- Spec text lives in Given / When / Then labels — not in comments.
- Stubs throw until implemented so CI stays red on unfinished scenarios.
- Discover impact with `git diff`; rewrite scenarios as system state / event / outcome.
- Do not invent a parallel `.feature` + step-definition layer.
