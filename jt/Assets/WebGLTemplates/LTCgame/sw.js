// Leave authentication, player data and Unity downloads to the browser.
self.addEventListener("fetch", event => {
  const request = event.request;
  const url = new URL(request.url);
  url.search = "";
  const scope = self.registration.scope;
  if (request.mode !== "navigate" || request.method !== "GET" ||
      (url.href !== scope && url.href !== scope + "index.html")) return;

  event.respondWith(fetch(request, { cache: "no-store" }).catch(() => new Response(
    `<!doctype html><html lang="zh-Hant"><meta charset="utf-8">
    <meta name="viewport" content="width=device-width,initial-scale=1">
    <title>LTCgame</title>
    <body style="background:#ebdfc8;color:#473628;text-align:center;padding:15vh 1rem;font:18px system-ui">
    <h1>LTCgame</h1><p>目前無法連線。請確認網路後再試一次。</p>
    <a style="color:#395636" href="./">重新載入遊戲</a></body></html>`,
    { status: 503, headers: { "Content-Type": "text/html; charset=utf-8" } }
  )));
});
