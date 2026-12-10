import assert from "node:assert/strict";
import { mkdtemp, rm } from "node:fs/promises";
import { tmpdir } from "node:os";
import path from "node:path";
import test from "node:test";
import { chromium, type Page } from "playwright";
import { Spec, setup } from "simplebehav";
import { PlaywrightBuilder, PlaywrightSetupContext, See } from "../src/index.ts";

const inventoryUrl = "https://simplebehav.test/inventory";

class InventoryPage {
  constructor(private readonly page: Page) {}

  async checkStock(): Promise<void> {
    await this.page.goto(inventoryUrl);
  }
}

test("setup callback prepares inventory before the customer checks stock", async (t) => {
  const artifacts = await mkdtemp(path.join(tmpdir(), "simplebehav-browser-setup-"));
  t.after(() => rm(artifacts, { recursive: true, force: true }));
  const browser = await chromium.launch({ headless: true });
  t.after(() => browser.close());
  const page = await browser.newPage();
  let setupCalls = 0;

  const stockedInventory = setup("three items are in stock", async (context) => {
    await Promise.resolve();
    assert.ok(context instanceof PlaywrightSetupContext);
    assert.equal(context.page, page);
    context.mockRoute(inventoryUrl, (route) => route.fulfill({
      contentType: "text/html",
      body: "<p>3 items in stock</p>",
    }));
    setupCalls++;
  });

  Spec.configure(new PlaywrightBuilder(page), artifacts, "Inventory");
  await Spec.scenario("Customer checks available inventory")
    .given(stockedInventory)
    .when("customer checks inventory", InventoryPage, (inventory) => {
      assert.equal(setupCalls, 1);
      return inventory.checkStock();
    })
    .then("three items are shown", See.textVisible("3 items in stock"))
    .run();

  assert.equal(setupCalls, 1);
});
