const assert = require("node:assert/strict");
const { chromium } = require("playwright-core");

const url = "http://127.0.0.1:8000/?ci-smoke";
const ready = "Web smoke: MainMenu ready with ";
const probe = "Web smoke: banner probe";

// Unity's loader sets SystemInfo.hasWebGPU from navigator.gpu.requestAdapter()
// before it starts the engine, so a browser can lack WebGPU in two ways.
const browsers = [
  { name: "WebGPU", gpu: "available", api: "WebGPU" },
  // Chrome on a blocklisted or missing GPU: navigator.gpu exists, no adapter.
  { name: "WebGPU without an adapter", gpu: "no-adapter", api: "OpenGLES3" },
  // Browsers that do not ship WebGPU have no navigator.gpu at all.
  { name: "no WebGPU", gpu: "hidden", api: "OpenGLES3" },
];

// The page template shows startup errors as a red banner, not on the console.
function readBanners(page) {
  return page.$$eval("#unity-warning > div", (divs) => divs.map((div) =>
    ({ text: div.textContent, error: div.style.background.includes("red") })));
}

async function loadMenu(browser, setup) {
  console.log(`--- ${setup.name}`);
  const page = await browser.newPage();
  const errors = new Set();
  page.on("console", (message) => {
    if (message.type() === "error") {
      if (errors.has(message.text())) return;
      errors.add(message.text());
    }
    console.log(`[${message.type()}] ${message.text()}`);
  });
  page.on("pageerror", (error) => errors.add(error.message));
  page.on("dialog", async (dialog) => {
    errors.add(dialog.message());
    await dialog.dismiss();
  });
  await page.addInitScript((gpu) => {
    if (gpu === "hidden") delete Navigator.prototype.gpu;
    if (gpu === "no-adapter") GPU.prototype.requestAdapter = () => Promise.resolve(null);

    // Exercise offline startup without sending requests to PlayFab.
    const fetch = globalThis.fetch;
    globalThis.fetch = (resource, options) => {
      const url = new URL(resource instanceof Request ? resource.url : resource, location.href);
      return url.hostname.endsWith(".playfabapi.com")
        ? Promise.reject(new TypeError("PlayFab unavailable during offline smoke test"))
        : fetch(resource, options);
    };
  }, setup.gpu);

  try {
    const [message] = await Promise.all([
      page.waitForEvent("console", {
        predicate: (event) => event.text().includes(ready),
        timeout: 120_000,
      }),
      page.goto(url, { waitUntil: "domcontentloaded" }),
    ]);
    await page.evaluate(() => new Promise((resolve) => {
      requestAnimationFrame(() => requestAnimationFrame(resolve));
    }));
    assert.equal(await page.evaluate(() => "gpu" in navigator), setup.gpu !== "hidden");
    const api = message.text().split(ready)[1].match(/^\w+/)[0];
    console.log(`Main menu reached using ${api}`);
    assert.equal(api, setup.api);

    // Prove the banner check can see an error before trusting it saw none.
    await page.evaluate((text) => unityShowBanner(text, "error"), probe);
    assert.ok((await readBanners(page)).some((banner) => banner.error && banner.text === probe),
      "The banner check did not see the template's error banner");
    await page.evaluate((text) => {
      for (const div of document.querySelectorAll("#unity-warning > div")) {
        if (div.textContent === text) div.remove();
      }
    }, probe);
  } finally {
    const banners = await readBanners(page).catch(() => []);
    for (const banner of banners) {
      console.log(`[banner] ${banner.text}`);
      if (banner.error) errors.add(banner.text);
    }
    await page.close();
    assert.deepEqual([...errors], [], `Browser reported errors (${setup.name})`);
  }
}

async function main() {
  const browser = await chromium.launch({
    channel: "chrome",
    args: [
      "--use-gl=angle", "--use-angle=swiftshader", "--enable-unsafe-swiftshader",
      "--enable-unsafe-webgpu", "--use-webgpu-adapter=swiftshader",
      // Keep Dawn and the canvas compositor on the same Vulkan software driver.
      "--use-vulkan=swiftshader", "--enable-features=Vulkan",
    ],
  });
  try {
    for (const setup of browsers) {
      try {
        await loadMenu(browser, setup);
      } catch (error) {
        console.error(error);
        process.exitCode = 1;
      }
    }
  } finally {
    await browser.close();
  }
}

main().catch((error) => {
  console.error(error);
  process.exitCode = 1;
});
