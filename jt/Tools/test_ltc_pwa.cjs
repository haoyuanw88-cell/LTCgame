// node Tools/test_ltc_pwa.cjs [Unity export directory]
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const vm = require("node:vm");
const root = process.argv[2] || path.join(__dirname, "../Assets/WebGLTemplates/LTCgame");
const read = name => fs.readFileSync(path.join(root, name), "utf8");

(async () => {
  const manifest = JSON.parse(read("manifest.webmanifest"));
  assert.equal(manifest.display, "standalone");
  assert.match(read("index.html"), /rel="manifest"[^>]*crossorigin="use-credentials"/);
  if (process.argv[2]) {
    assert.match(read("index.html"), /data-build="\d+"/);
    for (const icon of manifest.icons) {
      const png = fs.readFileSync(path.join(root, icon.src));
      assert.equal(png.readUInt32BE(16) + "x" + png.readUInt32BE(20), icon.sizes);
    }
  }

  const elements = { install: {hidden:true}, update: {hidden:true}, "app-actions": {} };
  const events = {};
  const window = { isSecureContext:true, addEventListener: (key, fn) => events[key] = fn };
  const document = { getElementById: id => elements[id], addEventListener: window.addEventListener,
    documentElement: {dataset: {build:"1"}} };
  let prompts = 0, checks = 0;
  vm.runInNewContext(read("pwa.js"), {window, document, navigator:{userAgent:"Chrome"},
    matchMedia: () => ({matches:false}), fetch: async () => {
      checks++;
      return new Response('<html data-build="2">');
    }});
  events.beforeinstallprompt({preventDefault() {}, prompt() { prompts++; }});
  assert.equal(elements.install.hidden, false);
  await elements.install.onclick();
  assert.equal(prompts, 1);
  window.LTCSetTitleVisible(false);
  await events.visibilitychange();
  assert.equal(checks, 0);
  assert.equal(elements["app-actions"].hidden, true);
  window.LTCSetTitleVisible(true);
  await new Promise(resolve => setImmediate(resolve));
  assert.equal(elements.update.hidden, false);

  const scope = "https://example.org/play/";
  vm.runInNewContext(read("sw.js"), {URL, Response, fetch: async () => { throw Error(); },
    self: {registration:{scope}, addEventListener: window.addEventListener}});
  let result;
  const navigate = url => events.fetch({request:{url, method:"GET", mode:"navigate"},
    respondWith(value) { result = value; }});
  navigate(scope + "api/profile");
  assert.equal(result, undefined);
  navigate(scope);
  assert.equal((await result).status, 503);
  console.log("PWA checks passed");
})();
