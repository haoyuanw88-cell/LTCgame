(() => {
  const actions = document.getElementById("app-actions");
  const install = document.getElementById("install");
  const update = document.getElementById("update");
  const standalone = matchMedia("(display-mode: standalone)").matches || navigator.standalone;
  const ios = /iPhone|iPad|iPod/.test(navigator.userAgent) ||
    (navigator.platform === "MacIntel" && navigator.maxTouchPoints > 1);
  let prompt;
  if (!standalone && window.isSecureContext) {
    install.hidden = !ios;
    window.addEventListener("beforeinstallprompt", event => {
      event.preventDefault();
      prompt = event;
      install.hidden = false;
    });
    window.addEventListener("appinstalled", () => {
      prompt = null;
      install.hidden = true;
    });
    install.onclick = async () => {
      if (!prompt) {
        alert("請在 Safari 點選「分享」→「加入主畫面」，若有「以網頁 App 開啟」請開啟，再點「加入」。");
        return;
      }
      const request = prompt;
      prompt = null;
      install.hidden = true;
      try {
        await request.prompt();
      } catch (error) {
        console.warn(error);
      }
    };
  }

  if ("serviceWorker" in navigator && window.isSecureContext) {
    navigator.serviceWorker.register("./sw.js").catch(console.warn);
  }

  async function checkVersion() {
    if (actions.hidden || document.hidden || !update.hidden) return;
    try {
      const response = await fetch("./index.html", { cache: "no-store" });
      if (!response.ok) return;
      const latest = (await response.text()).match(/data-build="(\d+)"/);
      if (latest && Number(latest[1]) > Number(document.documentElement.dataset.build)) {
        update.hidden = false;
      }
    } catch {
      // Retry on the next visit to the title screen or tab.
    }
  }
  window.LTCSetTitleVisible = visible => {
    actions.hidden = !visible;
    if (visible) checkVersion();
  };
  document.addEventListener("visibilitychange", checkVersion);
  update.onclick = () => location.reload();
})();
