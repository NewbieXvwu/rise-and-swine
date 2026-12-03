const assert = require("node:assert/strict");
const { chromium } = require("playwright-core");

const url = "http://127.0.0.1:8000/?ci-smoke";
const ready = "Web smoke: MainMenu ready with ";

async function loadMenu(browser, hideWebGpu) {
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
  await page.addInitScript((hideWebGpu) => {
    if (hideWebGpu) delete Navigator.prototype.gpu;

    // Exercise offline startup without sending requests to PlayFab.
    const fetch = globalThis.fetch;
    globalThis.fetch = (resource, options) => {
      const url = new URL(resource instanceof Request ? resource.url : resource, location.href);
      return url.hostname.endsWith(".playfabapi.com")
        ? Promise.reject(new TypeError("PlayFab unavailable during offline smoke test"))
        : fetch(resource, options);
    };
  }, hideWebGpu);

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
    const api = message.text().split(ready)[1].match(/^\w+/)[0];
    console.log(`Main menu reached using ${api}`);
    if (!hideWebGpu && api === "OpenGLES3" &&
        !await page.evaluate(async () => Boolean(await navigator.gpu?.requestAdapter()))) {
      console.log("::notice::Chrome exposed no WebGPU adapter. WebGL 2 fallback loaded.");
    } else {
      assert.equal(api, hideWebGpu ? "OpenGLES3" : "WebGPU");
    }
  } finally {
    await page.close();
    assert.deepEqual([...errors], [], "Browser reported errors");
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
    for (const hideWebGpu of [true, false]) {
      try {
        await loadMenu(browser, hideWebGpu);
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
