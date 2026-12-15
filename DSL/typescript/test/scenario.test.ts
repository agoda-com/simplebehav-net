import assert from "node:assert/strict";
import { mkdir, mkdtemp, readdir, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import path from "node:path";
import test from "node:test";
import { readFile } from "node:fs/promises";
import {
  type Assertion,
  type Constructable,
  type GivenToken,
  type ScenarioDefinition,
  type ThenToken,
  type SetupContext,
  type SystemUnderTestBuilder,
  Spec,
  setup,
  slug,
} from "../src/index.ts";
import { generateSuitePage } from "../src/suiteReport.ts";

class Widget {
  readonly name = "widget";
}

test("Spec rejects an empty artifact output directory", () => {
  assert.throws(
    () => new Spec(new RecordingBuilder(), ""),
    /non-empty output directory/,
  );
});

test("scenario records Given When Then and writes bundle.json", async () => {
    let spec: Spec;
  const out = await mkdtemp(path.join(tmpdir(), "simplebehav-"));
  const adapter = new RecordingBuilder();
  spec = new Spec(adapter, out, { projectName: "sample", suite: ["sample", "Scenario"] });



  await spec.scenario("AddsItem")
    .given(setup("catalog is stocked"))
    .when("user adds the item", Widget, (widget) => {
      adapter.seen = widget.name;
    })
    .then("cart shows the item", {
      label: "cart shows the item",
      async run() {
        assert.equal(adapter.seen, "widget");
      },
    } satisfies Assertion)
    .run();

  assert.deepEqual(adapter.applied, ["catalog is stocked"]);
  const bundles = await findBundles(out);
  assert.equal(bundles.length, 1);
  const pages = await findNamed(out, "index.html");
  assert.equal(pages.length, 1);
  const html = await readFile(pages[0], "utf8");
  assert.match(html, /AddsItem/);
  assert.match(html, /ALL PASSED/);
  assert.match(html, /Given catalog is stocked/);
  assert.match(html, /When user adds the item/);
  assert.match(html, /Then cart shows the item/);
});

test("a failed scenario still writes the suite page", async () => {
    let spec: Spec;
  const out = await mkdtemp(path.join(tmpdir(), "simplebehav-"));
  spec = new Spec(new RecordingBuilder(), out, { projectName: "sample", suite: ["sample", "Scenario"] });



  await assert.rejects(
    () => spec.scenario("RejectsItem")
      .when("user adds the item", Widget, () => undefined)
      .then("cart shows the item", {
        label: "cart shows the item",
        async run() {
          throw new Error("timeout");
        },
      } satisfies Assertion)
      .run(),
    /RejectsItem/,
  );

  const pages = await findNamed(out, "index.html");
  const html = await readFile(pages[0], "utf8");
  assert.match(html, /1 FAILED/);
  assert.match(html, /pre-error/);
  assert.match(html, /data-title="RejectsItem" open/);
});

test("suite page lists scenarios and points at the trace viewer", () => {
  const html = generateSuitePage("CheckoutTests", [
    {
      slug: "user-places-order",
      bundle: {
        id: "1",
        title: "user places order",
        status: "pass",
        startedAt: "2026-11-09T00:00:00.000Z",
        durationMs: 1234,
        steps: [
          { type: "Setup", label: "checkout page is available", durationMs: 4 },
          { type: "Assert", label: "toast visible", durationMs: 300 },
        ],
      },
    },
    {
      slug: "user-clears-card",
      bundle: {
        id: "2",
        title: "user clears card",
        status: "fail",
        startedAt: "2026-11-09T00:00:01.000Z",
        durationMs: 40,
        steps: [{ type: "Assert", label: "FAILED: timeout", durationMs: 40, error: "timeout" }],
      },
    },
  ], "../../trace-viewer/index.html");

  assert.match(html, /CheckoutTests/);
  assert.match(html, /Given checkout page is available/);
  assert.match(html, /1 FAILED/);
  assert.match(html, /"\.\.\/\.\.\/trace-viewer\/index\.html"/);
  assert.match(html, /data-title="user clears card" open/);
  assert.equal(html.includes("data:image/png;base64"), false);
});

test("long titles do not share a directory", () => {
  const method = "UserFilledAllPropertyDetailsUpdatesThemProceedToTheNextStepAndValidatePayload";
  const mobile = slug(`${method}[chromium-mobile ${method}]`);
  const desktop = slug(`${method}[chromium-desktop ${method}]`);
  assert.notEqual(mobile, desktop);
  assert.ok(mobile.length <= 80);
});

for (const [firstTitle, duplicateTitle] of [
  ["AddsItem", "AddsItem"],
  ["AddsItem!", "AddsItem?"],
]) {
  test(`artifact collision rejects "${duplicateTitle}" after "${firstTitle}" without overwriting artifacts`, async () => {
    let spec: Spec;
    const out = await mkdtemp(path.join(tmpdir(), "simplebehav-"));
    spec = new Spec(new RecordingBuilder(), out, { projectName: "sample", suite: ["sample", "Scenario"] });




    await recordedScenario(spec, firstTitle, "first action").run();
    const dir = path.join(out, "sample", "Scenario", slug(firstTitle));
    const files = [
      path.join(dir, "bundle.json"),
      path.join(dir, "cucumber.json"),
      path.join(path.dirname(dir), "index.html"),
      path.join(dir, "trace.zip"),
    ];
    await writeFile(files[3], "first trace");
    const originalArtifacts = await Promise.all(files.map((file) => readFile(file)));

    const duplicateBuilder = new CollisionRecordingBuilder();
    spec = new Spec(duplicateBuilder, out, { projectName: "sample", suite: ["sample", "Scenario"] });
    const duplicate = spec.scenario(duplicateTitle)
      .given(setup("duplicate setup"))
      .when("duplicate action", Widget, () => {
        duplicateBuilder.calls.push("action");
      })
      .then("duplicate assertion", {
        label: "duplicate assertion",
        async run() {
          duplicateBuilder.calls.push("assertion");
        },
      });
    await assert.rejects(duplicate.run(), {
      message: `[simplebehav] Scenario name collision: "${duplicateTitle}" conflicts with "${firstTitle}". Both resolve to artifact path "${path.resolve(dir)}". Use a unique scenario name or variant.`,
    });

    assert.deepEqual(duplicateBuilder.calls, []);
    assert.deepEqual(await Promise.all(files.map((file) => readFile(file))), originalArtifacts);
    assert.deepEqual(await findBundles(out), [path.join(dir, "bundle.json")]);
  });
}

for (const alias of ["suite", "output"]) {
  for (const batch of [false, true]) {
    test(`case-only ${alias} aliases reject ${batch ? "batch" : "standalone"} execution and preserve artifacts`, async () => {
    let spec: Spec;
      const root = await mkdtemp(path.join(tmpdir(), "simplebehav-case-collision-"));
      const out = path.join(root, "Artifacts");
      spec = new Spec(new RecordingBuilder(), out, { projectName: "sample", suite: ["sample", "Scenario"] });
      spec = new Spec(new RecordingBuilder(), out, { projectName: "sample", suite: ["sample", "Checkout"] });


      await recordedScenario(spec, "AddsItem", "first action").run();
      const dir = path.join(out, "sample", "Checkout", "addsitem");
      const files = [
        path.join(dir, "bundle.json"),
        path.join(dir, "cucumber.json"),
        path.join(path.dirname(dir), "index.html"),
        path.join(dir, "trace.zip"),
      ];
      await writeFile(files[3], "first trace");
      const originalArtifacts = await Promise.all(files.map((file) => readFile(file)));
      assert.deepEqual(await readdir(root), ["Artifacts"]);
      assert.deepEqual(await readdir(path.join(out, "sample")), ["Checkout"]);

      const duplicateOut = alias === "output" ? path.join(root, "artifacts") : out;
      const duplicateSuite = ["sample", alias === "suite" ? "checkout" : "Checkout"];
      const adapter = new CollisionRecordingBuilder();
      const effects: string[] = [];
      spec = new Spec(adapter, duplicateOut, { projectName: "sample", suite: ["sample", "Scenario"] });
      spec = new Spec(adapter, duplicateOut, { projectName: "sample", suite: duplicateSuite });
      const duplicatePath = path.resolve(duplicateOut, ...duplicateSuite, "addsitem");
      await assert.rejects(
        batch
          ? spec.runScenarios([{ name: "AddsItem", build: (token) => {
            effects.push("build");
            return batchScenario(token, "duplicate action", effects);
          } }])
          : recordedScenario(spec, "AddsItem", "duplicate action").run(),
        {
          message: `[simplebehav] Scenario name collision: "AddsItem" conflicts with "AddsItem". Both resolve to artifact path "${duplicatePath}". Use a unique scenario name or variant.`,
        },
      );
      assert.deepEqual(adapter.calls, []);
      assert.deepEqual(effects, []);
      assert.deepEqual(await Promise.all(files.map((file) => readFile(file))), originalArtifacts);
      assert.deepEqual(await findBundles(out), [path.join(dir, "bundle.json")]);
    });
  }
}

for (const failure of ["context", "action"]) {
  test(`a first scenario failing during ${failure} retains its artifact claim`, async () => {
    let spec: Spec;
    const out = await mkdtemp(path.join(tmpdir(), "simplebehav-"));
    const firstBuilder = new CollisionRecordingBuilder();
    firstBuilder.failContext = failure === "context";
    spec = new Spec(firstBuilder, out, { projectName: "sample", suite: ["sample", "Scenario"] });



    await assert.rejects(
      spec.scenario("AddsItem!")
        .when("first action", Widget, () => {
          throw new Error("first failure");
        })
        .then("first assertion", {
          label: "first assertion",
          async run() {},
        })
        .run(),
      /first failure/,
    );
    const files = [
      ...await findNamed(out, "bundle.json"),
      ...await findNamed(out, "cucumber.json"),
      ...await findNamed(out, "index.html"),
    ];
    const originalArtifacts = await Promise.all(files.map((file) => readFile(file)));
    const duplicateBuilder = new CollisionRecordingBuilder();
    spec = new Spec(duplicateBuilder, out, { projectName: "sample", suite: ["sample", "Scenario"] });

    await assert.rejects(recordedScenario(spec, "AddsItem?", "duplicate action").run(), {
      message: `[simplebehav] Scenario name collision: "AddsItem?" conflicts with "AddsItem!". Both resolve to artifact path "${path.resolve(out, "sample", "Scenario", "addsitem")}". Use a unique scenario name or variant.`,
    });

    assert.deepEqual(duplicateBuilder.calls, []);
    assert.deepEqual(await Promise.all(files.map((file) => readFile(file))), originalArtifacts);
    assert.equal((await findBundles(out)).length, failure === "context" ? 0 : 1);
  });
}

test("artifact collision detects normalized absolute directory aliases", async () => {
    let spec: Spec;
  const out = await mkdtemp(path.join(tmpdir(), "simplebehav-"));
  spec = new Spec(new RecordingBuilder(), out, { projectName: "sample", suite: ["sample", "Scenario"] });



  await recordedScenario(spec, "AddsItem", "first action").run();

  spec = new Spec(new RecordingBuilder(), path.relative(process.cwd(), out), { projectName: "sample", suite: ["sample", "Scenario"] });
  spec = new Spec(new RecordingBuilder(), path.relative(process.cwd(), out), { projectName: "sample", suite: ["sample", ".", "Scenario"] });
  await assert.rejects(recordedScenario(spec, "AddsItem", "duplicate action").run(), {
    message: `[simplebehav] Scenario name collision: "AddsItem" conflicts with "AddsItem". Both resolve to artifact path "${path.resolve(out, "sample", "Scenario", "addsitem")}". Use a unique scenario name or variant.`,
  });
});

test("existing artifacts from a previous process do not claim the scenario path", async () => {
    let spec: Spec;
  const out = await mkdtemp(path.join(tmpdir(), "simplebehav-"));
  const dir = path.join(out, "sample", "Scenario", "addsitem");
  await mkdir(dir, { recursive: true });
  await writeFile(path.join(dir, "bundle.json"), JSON.stringify({ title: "previous run" }));
  await writeFile(path.join(dir, "cucumber.json"), "previous cucumber report");
  spec = new Spec(new RecordingBuilder(), out, { projectName: "sample", suite: ["sample", "Scenario"] });




  await recordedScenario(spec, "AddsItem", "current action").run();

  const bundle = JSON.parse(await readFile(path.join(dir, "bundle.json"), "utf8"));
  assert.equal(bundle.title, "AddsItem");
  assert.equal(bundle.status, "pass");
  assert.equal(bundle.steps[0].label, "current action");
  assert.match(await readFile(path.join(dir, "cucumber.json"), "utf8"), /current action/);
});

test("concurrent artifact claims allow only the first scenario to write", async () => {
    let spec: Spec;
  const out = await mkdtemp(path.join(tmpdir(), "simplebehav-"));
  spec = new Spec(new RecordingBuilder(), out, { projectName: "sample", suite: ["sample", "Scenario"] });



  const first = recordedScenario(spec, "AddsItem!", "first action");
  const duplicate = recordedScenario(spec, "AddsItem?", "duplicate action");

  const results = await Promise.allSettled([first.run(), duplicate.run()]);

  assert.equal(results[0].status, "fulfilled");
  assert.equal(results[1].status, "rejected");
  const dir = path.join(out, "sample", "Scenario", "addsitem");
  if (results[1].status === "rejected") {
    assert.equal(
      results[1].reason.message,
      `[simplebehav] Scenario name collision: "AddsItem?" conflicts with "AddsItem!". Both resolve to artifact path "${path.resolve(dir)}". Use a unique scenario name or variant.`,
    );
  }
  const bundle = JSON.parse(await readFile(path.join(dir, "bundle.json"), "utf8"));
  assert.equal(bundle.title, "AddsItem!");
  assert.equal(bundle.steps[0].label, "first action");
  const cucumberReport = await readFile(path.join(dir, "cucumber.json"), "utf8");
  assert.match(cucumberReport, /first action/);
  assert.doesNotMatch(cucumberReport, /duplicate action/);
});

test("running the same scenario token twice rejects the second emission", async () => {
    let spec: Spec;
  const out = await mkdtemp(path.join(tmpdir(), "simplebehav-"));
  spec = new Spec(new RecordingBuilder(), out, { projectName: "sample", suite: ["sample", "Scenario"] });



  const scenario = recordedScenario(spec, "AddsItem", "first action");
  await scenario.run();
  const file = path.join(out, "sample", "Scenario", "addsitem", "bundle.json");
  const originalBundle = await readFile(file);

  await assert.rejects(scenario.run(), /Scenario name collision/);

  assert.deepEqual(await readFile(file), originalBundle);
});

for (const [first, last] of [["Repeated", "Repeated"], ["Repeated!", "Repeated?"]]) {
  test(`batch rejects late collision between "${first}" and "${last}" before any work`, async () => {
    let spec: Spec;
    const out = await mkdtemp(path.join(tmpdir(), "simplebehav-"));
    const adapter = new CollisionRecordingBuilder();
    const calls: string[] = [];
    spec = new Spec(adapter, out, { projectName: "sample", suite: ["sample", "Scenario"] });


    spec = new Spec(adapter, out, { projectName: "sample", suite: ["sample", "Scenario"], configureScenario: (token) => { calls.push("configure"); return token; } });
    const build = (token: GivenToken) => {
      calls.push("build");
      return batchScenario(token, "action", calls);
    };
    const dir = path.resolve(out, "sample", "Scenario", slug(first));
    await assert.rejects(spec.runScenarios([
      { name: "Unique", build },
      { name: first, build },
      { name: last, build },
    ]), {
      message: `[simplebehav] Scenario name collision: "${last}" conflicts with "${first}". Both resolve to artifact path "${dir}". Use a unique scenario name or variant.`,
    });
    assert.deepEqual(calls, []);
    assert.deepEqual(adapter.calls, []);
    assert.deepEqual(await readdir(out), []);

    spec = new Spec(adapter, out, { projectName: "sample", suite: ["sample", "Scenario"] });
    await spec.runScenarios([{ name: "Unique", build }, { name: first, build }]);
    assert.deepEqual(calls, ["build", "action", "assertion", "build", "action", "assertion"]);
    assert.equal((await findBundles(out)).length, 2);
  });
}

test("batch captures entries and configuration and executes in order with distinct variants", async () => {
    let spec: Spec;
  const out = await mkdtemp(path.join(tmpdir(), "simplebehav-"));
  const otherOut = await mkdtemp(path.join(tmpdir(), "simplebehav-"));
  const calls: string[] = [];
  const adapter = new CollisionRecordingBuilder();
  const otherAdapter = new CollisionRecordingBuilder();
  const suite = ["sample", "Scenario"];
  spec = new Spec(adapter, out, { projectName: "sample", suite: ["sample", "Scenario"] });
  spec = new Spec(adapter, out, { projectName: "sample", suite, resolveVariant: () => { calls.push("resolve"); return "default"; }, configureScenario: (token) => { calls.push("configure"); return token; } });
  const entries: ScenarioDefinition[] = [
    { name: "Item", variant: "one", build: (token) => {
      calls.push("first build");
      entries[1].name = "Changed";
      entries[1].build = () => { throw new Error("changed build"); };
      suite[1] = "Changed";
      new Spec(otherAdapter, otherOut, { projectName: "other", configureScenario: () => { throw new Error("changed configure"); } });
      return batchScenario(token, "first", calls);
    } },
    { name: "Item", build: (token) => { calls.push("second build"); return batchScenario(token, "second", calls); } },
  ];
  await spec.runScenarios(entries);
  assert.deepEqual(calls, ["resolve", "configure", "first build", "first", "assertion", "configure", "second build", "second", "assertion"]);
  for (const [title, action] of [["Item[one]", "first"], ["Item[default]", "second"]]) {
    const bundle = JSON.parse(await readFile(path.join(out, "sample", "Scenario", slug(title), "bundle.json"), "utf8"));
    assert.equal(bundle.title, title);
    assert.equal(bundle.steps[0].label, action);
  }
  assert.deepEqual(otherAdapter.calls, []);
  assert.deepEqual(await readdir(otherOut), []);


});

test("empty and malformed batches have no side effects or reservations", async () => {
    let spec: Spec;
  const out = await mkdtemp(path.join(tmpdir(), "simplebehav-"));
  const adapter = new CollisionRecordingBuilder();
  spec = new Spec(adapter, out, { projectName: "sample", suite: ["sample", "Scenario"] });

  let resolved = 0;
  spec = new Spec(adapter, out, { projectName: "sample", suite: ["sample", "Scenario"], resolveVariant: () => { resolved++; return undefined; }, configureScenario: () => { throw new Error("unexpected configure"); } });
  await spec.runScenarios([]);
  const build = (token: GivenToken) => batchScenario(token, "action", []);
  await assert.rejects(spec.runScenarios([{ name: "Valid", build }, { name: "", build }]));
  await assert.rejects(spec.runScenarios([{ name: "Valid", build }, { name: "Invalid", build: null as never }]));
  assert.equal(resolved, 0);
  assert.deepEqual(adapter.calls, []);
  assert.deepEqual(await readdir(out), []);

  spec = new Spec(adapter, out, { projectName: "sample", suite: ["sample", "Scenario"], resolveVariant: () => { resolved++; return undefined; } });
  await spec.runScenarios([{ name: "Valid", build }]);
  assert.equal(resolved, 1);

});

test("batch collision with a standalone claim preserves artifacts and leaves other paths free", async () => {
    let spec: Spec;
  const out = await mkdtemp(path.join(tmpdir(), "simplebehav-"));
  spec = new Spec(new RecordingBuilder(), out, { projectName: "sample", suite: ["sample", "Scenario"] });



  await recordedScenario(spec, "Existing!", "original").run();
  const dir = path.join(out, "sample", "Scenario", "existing");
  const files = [path.join(dir, "bundle.json"), path.join(dir, "cucumber.json"), path.join(path.dirname(dir), "index.html")];
  const before = await Promise.all(files.map((file) => readFile(file)));
  const adapter = new CollisionRecordingBuilder();
  const calls: string[] = [];
  spec = new Spec(adapter, out, { projectName: "sample", suite: ["sample", "Scenario"] });
  const build = (token: GivenToken) => batchScenario(token, "new", calls);
  await assert.rejects(spec.runScenarios([{ name: "Free", build }, { name: "Existing?", build }]), /Scenario name collision/);
  assert.deepEqual(adapter.calls, []);
  assert.deepEqual(calls, []);
  assert.deepEqual(await Promise.all(files.map((file) => readFile(file))), before);
  await spec.runScenarios([{ name: "Free", build }]);
});

test("concurrent conflicting batches leave no partial loser claims", async () => {
    let spec: Spec;
  const out = await mkdtemp(path.join(tmpdir(), "simplebehav-"));
  spec = new Spec(new RecordingBuilder(), out, { projectName: "sample", suite: ["sample", "Scenario"] });



  const calls: string[] = [];
  const build = (token: GivenToken) => batchScenario(token, "action", calls);
  const results = await Promise.allSettled([
    spec.runScenarios([{ name: "Winner", build }, { name: "Shared!", build }]),
    spec.runScenarios([{ name: "Loser", build }, { name: "Shared?", build }]),
  ]);
  assert.equal(results[0].status, "fulfilled");
  assert.equal(results[1].status, "rejected");
  assert.deepEqual(calls, ["action", "assertion", "action", "assertion"]);
  await spec.runScenarios([{ name: "Loser", build }]);
  assert.equal((await findBundles(out)).length, 3);
});

test("pre-reserved token cannot execute twice or overwrite its artifact", async () => {
    let spec: Spec;
  const out = await mkdtemp(path.join(tmpdir(), "simplebehav-"));
  const adapter = new CollisionRecordingBuilder();
  spec = new Spec(adapter, out, { projectName: "sample", suite: ["sample", "Scenario"] });



  let retained: ThenToken | undefined;
  await spec.runScenarios([{ name: "Once", build: (token) => {
    retained = batchScenario(token, "first", []);
    return retained;
  } }]);
  const file = path.join(out, "sample", "Scenario", "once", "bundle.json");
  const before = await readFile(file);
  const calls = [...adapter.calls];
  await assert.rejects(retained!.run(), /already executed/);
  assert.deepEqual(adapter.calls, calls);
  assert.deepEqual(await readFile(file), before);
});

for (const foreignName of ["Foreign", "Expected"]) {
  test(`batch rejects a token from another runner named "${foreignName}" without executing it`, async () => {
    let spec: Spec;
    const out = await mkdtemp(path.join(tmpdir(), "simplebehav-"));
    const foreignOut = await mkdtemp(path.join(tmpdir(), "simplebehav-foreign-"));
    const foreignAdapter = new CollisionRecordingBuilder();
    const adapter = new CollisionRecordingBuilder();
    const effects: string[] = [];
    spec = new Spec(foreignAdapter, foreignOut, { projectName: "sample", suite: ["sample", "Scenario"] });



    const foreign = batchScenario(
      spec.scenario(foreignName).given(setup("foreign setup")),
      "foreign action",
      effects,
    );
    spec = new Spec(adapter, out, { projectName: "sample", suite: ["sample", "Scenario"] });
    let laterBuilt = false;

    await assert.rejects(spec.runScenarios([
      { name: "Expected", build: () => foreign },
      { name: "Later", build: (token) => {
        laterBuilt = true;
        return batchScenario(token, "later action", effects);
      } },
    ]), Error);

    assert.equal(laterBuilt, false);
    assert.deepEqual(effects, []);
    assert.deepEqual(foreignAdapter.calls, []);
    assert.deepEqual(adapter.calls, []);
    assert.deepEqual(await readdir(out), []);
    assert.deepEqual(await readdir(foreignOut), []);

    await foreign.run();
    assert.deepEqual(effects, ["foreign action", "assertion"]);
    assert.deepEqual(foreignAdapter.applied, ["foreign setup"]);
    const bundle = JSON.parse(await readFile(
      path.join(foreignOut, "sample", "Scenario", foreignName.toLowerCase(), "bundle.json"),
      "utf8",
    ));
    assert.equal(bundle.title, foreignName);
    assert.equal(bundle.steps[1].label, "foreign action");
  });
}

test("a failed batch retains reservations for entries not yet executed", async () => {
    let spec: Spec;
  const out = await mkdtemp(path.join(tmpdir(), "simplebehav-"));
  const adapter = new CollisionRecordingBuilder();
  adapter.failContext = true;
  spec = new Spec(adapter, out, { projectName: "sample", suite: ["sample", "Scenario"] });



  const build = (token: GivenToken) => batchScenario(token, "action", []);
  await assert.rejects(spec.runScenarios([{ name: "First", build }, { name: "Later", build }]), /first failure/);
  const nextAdapter = new CollisionRecordingBuilder();
  spec = new Spec(nextAdapter, out, { projectName: "sample", suite: ["sample", "Scenario"] });
  await assert.rejects(spec.runScenarios([{ name: "Later", build }]), /Scenario name collision/);
  assert.deepEqual(nextAdapter.calls, []);
  assert.deepEqual(await readdir(out), []);
});

test("identical batch titles are independent across suites and output roots", async () => {
    let spec: Spec;
  const out = await mkdtemp(path.join(tmpdir(), "simplebehav-"));
  const otherOut = await mkdtemp(path.join(tmpdir(), "simplebehav-"));
  spec = new Spec(new RecordingBuilder(), out, { projectName: "sample", suite: ["sample", "Scenario"] });


  const build = (token: GivenToken) => batchScenario(token, "action", []);
  spec = new Spec(new RecordingBuilder(), out, { projectName: "sample", suite: ["sample", "One"] });
  await spec.runScenarios([{ name: "Same", build }]);
  spec = new Spec(new RecordingBuilder(), out, { projectName: "sample", suite: ["sample", "Two"] });
  await spec.runScenarios([{ name: "Same", build }]);
  spec = new Spec(new RecordingBuilder(), otherOut, { projectName: "sample", suite: ["sample", "Scenario"] });
  spec = new Spec(new RecordingBuilder(), otherOut, { projectName: "sample", suite: ["sample", "One"] });
  await spec.runScenarios([{ name: "Same", build }]);
  assert.equal((await findBundles(out)).length, 2);
  assert.equal((await findBundles(otherOut)).length, 1);
});

test("overlapping specs keep fixtures, metadata, variants and artifacts independent", async () => {
  const root = await mkdtemp(path.join(tmpdir(), "simplebehav-isolation-"));
  const firstBuilder = new RecordingBuilder();
  const secondBuilder = new RecordingBuilder();
  const firstSuite = ["project-a", "suite-a"];
  const secondSuite = ["project-b", "suite-b"];
  const first = new Spec(firstBuilder, path.join(root, "a"), {
    projectName: "project-a",
    suite: firstSuite,
    testName: "scenario-a",
    resolveVariant: () => "variant-a",
    configureScenario: (token) => token.given(setup("fixture-a")),
  });
  const second = new Spec(secondBuilder, path.join(root, "b"), {
    projectName: "project-b",
    suite: secondSuite,
    testName: "scenario-b",
    resolveVariant: () => "variant-b",
    configureScenario: (token) => token.given(setup("fixture-b")),
  });
  firstSuite[1] = "changed-a";
  secondSuite[1] = "changed-b";

  let started = 0;
  let release!: () => void;
  const bothStarted = new Promise<void>((resolve) => { release = resolve; });
  const action = async () => {
    if (++started === 2) release();
    await bothStarted;
  };
  const firstRun = first.scenario().when("action-a", Widget, action).then("fixture-a observed", {
    label: "fixture-a observed",
    async run() { assert.deepEqual(firstBuilder.applied, ["fixture-a"]); },
  }).run();
  const secondRun = second.scenario().when("action-b", Widget, action).then("fixture-b observed", {
    label: "fixture-b observed",
    async run() { assert.deepEqual(secondBuilder.applied, ["fixture-b"]); },
  }).run();
  await Promise.all([firstRun, secondRun]);

  for (const [output, project, suite, title, fixture, actionLabel] of [
    ["a", "project-a", "suite-a", "scenario-a[variant-a]", "fixture-a", "action-a"],
    ["b", "project-b", "suite-b", "scenario-b[variant-b]", "fixture-b", "action-b"],
  ]) {
    const dir = path.join(root, output, project, suite, slug(title));
    const bundle = JSON.parse(await readFile(path.join(dir, "bundle.json"), "utf8"));
    assert.equal(bundle.title, title);
    assert.equal(bundle.status, "pass");
    assert.deepEqual(bundle.steps.map((step: { label: string }) => step.label), [fixture, actionLabel, `${fixture} observed`]);
    const cucumber = JSON.parse(await readFile(path.join(dir, "cucumber.json"), "utf8"));
    assert.equal(cucumber[0].name, suite);
    assert.equal(cucumber[0].elements[0].name, title);
    assert.deepEqual(await findBundles(path.join(root, output)), [path.join(dir, "bundle.json")]);
  }
});

function batchScenario(token: GivenToken, label: string, calls: string[]): ThenToken {
  return token.when(label, Widget, () => { calls.push(label); }).then("observed", {
    label: "observed",
    async run() { calls.push("assertion"); },
  });
}

function recordedScenario(spec: Spec, name: string, label: string) {
  let observed: string | undefined;
  return spec.scenario(name)
    .when(label, Widget, (widget) => {
      observed = widget.name;
    })
    .then("the widget was used", {
      label: "the widget was used",
      async run() {
        assert.equal(observed, "widget");
      },
    });
}

async function findBundles(root: string): Promise<string[]> {
  return findNamed(root, "bundle.json");
}

async function findNamed(root: string, name: string): Promise<string[]> {
  const found: string[] = [];
  async function walk(dir: string): Promise<void> {
    for (const entry of await readdir(dir, { withFileTypes: true })) {
      const full = path.join(dir, entry.name);
      if (entry.isDirectory()) await walk(full);
      else if (entry.name === name) found.push(full);
    }
  }
  await walk(root);
  return found;
}

class RecordingBuilder implements SystemUnderTestBuilder {
  readonly applied: string[] = [];
  seen: string | undefined;
  private readonly context: SetupContext = {};

  async initialize(): Promise<void> {}
  createContext(): SetupContext {
    return this.context;
  }
  async apply(_context: SetupContext, item: { label: string }): Promise<void> {
    this.applied.push(item.label);
  }
  construct<T>(_context: SetupContext, type: Constructable<T>): T {
    return new type();
  }
  async dispose(): Promise<void> {}
}

class CollisionRecordingBuilder extends RecordingBuilder {
  readonly calls: string[] = [];
  failContext = false;

  override createContext(): SetupContext {
    this.calls.push("context");
    if (this.failContext) throw new Error("first failure");
    return super.createContext();
  }

  override async apply(context: SetupContext, item: { label: string }): Promise<void> {
    this.calls.push("setup");
    await super.apply(context, item);
  }

  override construct<T>(context: SetupContext, type: Constructable<T>): T {
    this.calls.push("construct");
    return super.construct(context, type);
  }

  async startTrace(): Promise<void> {
    this.calls.push("startTrace");
  }

  async stopTrace(): Promise<void> {
    this.calls.push("stopTrace");
  }

  async ensureViewer(): Promise<void> {
    this.calls.push("ensureViewer");
  }
}
