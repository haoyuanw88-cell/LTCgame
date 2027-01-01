(() => {
  const nativeFetch = window.fetch;
  const dataURL = new URL("Build/__DATA_FILE__", document.baseURI);
  const partsURL = new URL("Build/data-__HASH__/", document.baseURI);
  const cacheName = "ltc-unity-" + partsURL.pathname;
  async function openAssetCache() {
    try {
      if (!window.caches) return null;
      if (navigator.storage?.estimate && !await caches.has(cacheName)) {
        const { quota, usage } = await navigator.storage.estimate();
        if (quota - usage < compressedLength * 1.25) return null;
      }
      return await caches.open(cacheName);
    } catch { return null; }
  }
  const partCount = __PARTS__;
  const compressedLength = __LENGTH__;
  const decodedLength = __DECODED__;

  window.fetch = function fetchUnityData(input, options) {
    const url = new URL(input instanceof Request ? input.url : input, document.baseURI);
    if (url.href !== dataURL.href) return nativeFetch.call(window, input, options);

    const cancellation = new AbortController();
    const signal = options?.signal ?? (input instanceof Request ? input.signal : null);
    const abort = () => cancellation.abort(signal?.reason);
    if (signal?.aborted) abort();
    else signal?.addEventListener("abort", abort, { once: true });
    const cleanup = () => signal?.removeEventListener("abort", abort);
    let nextPart = 0;
    // Keep a small look-ahead window. Only the current stream is consumed.
    const pending = new Map();
    const storage = openAssetCache();
    const ahead = navigator.connection?.saveData || navigator.deviceMemory <= 2 ? 2 : 3;
    async function openPart(index) {
      const filename = String(index).padStart(2, "0") + ".bin";
      const url = new URL(filename, partsURL);
      const cache = await storage;
      if (cache) {
        const hit = await cache.match(url.href).catch(() => null);
        if (hit?.ok && hit.body) return hit;
      }
      for (let attempt = 0; attempt < 2; attempt++) {
        try {
          const response = await nativeFetch.call(window, url, {
            signal: cancellation.signal,
            // The directory contains the content hash of this build.
            cache: attempt ? "reload" : "force-cache"
          });
          if (response.ok && response.body) {
            if (cache && response.status === 200 && !response.headers.get("Content-Type")?.includes("text/html"))
              cache.put(url.href, response.clone()).catch(() => {});
            return response;
          }
          throw new Error("Unity asset part " + filename + " returned HTTP " + response.status);
        } catch (error) {
          if (attempt || cancellation.signal.aborted) return { error };
        }
      }
    }
    function schedule() {
      for (let i = nextPart; i < Math.min(nextPart + ahead, partCount); i++) {
        if (!pending.has(i)) pending.set(i, openPart(i));
      }
    }
    schedule();
    let reader;
    const compressed = new ReadableStream({
      async pull(controller) {
        try {
          while (nextPart < partCount) {
            if (!reader) {
              const response = await pending.get(nextPart);
              if (response.error) throw response.error;
              reader = response.body.getReader();
            }
            const result = await reader.read();
            if (!result.done) {
              controller.enqueue(result.value);
              return;
            }
            reader.releaseLock();
            reader = undefined;
            pending.delete(nextPart++);
            schedule();
          }
          cleanup();
          controller.close();
          if (await storage) caches.keys().then(keys => Promise.all(keys
            .filter(key => key.startsWith("ltc-unity-/Build/data-") && key !== cacheName)
            .map(key => caches.delete(key)))).catch(() => {});
        } catch (error) {
          cancellation.abort(error);
          if (await storage) caches.delete(cacheName).catch(() => {});
          cleanup();
          controller.error(error);
        }
      },
      cancel(reason) {
        cleanup();
        cancellation.abort(reason);
        return reader?.cancel(reason);
      }
    });

    const canDecompress = typeof DecompressionStream === "function";
    const stream = canDecompress ? compressed.pipeThrough(new DecompressionStream("gzip")) : compressed;
    return Promise.resolve(new Response(stream, {
      headers: {
        "Content-Type": "application/octet-stream",
        "Content-Length": String(canDecompress ? decodedLength : compressedLength)
      }
    }));
  };
})();
