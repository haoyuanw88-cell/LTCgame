(() => {
  const button = document.getElementById("google-sign-in");
  let unity;
  let active;
  let sdk;

  function loadGoogle() {
    if (window.google?.accounts?.id) return Promise.resolve(window.google.accounts.id);
    if (sdk) return sdk;

    const script = document.createElement("script");
    script.src = "https://accounts.google.com/gsi/client";
    script.async = true;
    sdk = new Promise((resolve, reject) => {
      script.onload = () => resolve(window.google.accounts.id);
      script.onerror = () => reject(new Error("Google Identity Services failed to load"));
      document.head.append(script);
    }).catch((error) => {
      script.remove();
      sdk = undefined;
      throw error;
    });
    return sdk;
  }

  function clearButton() {
    button.hidden = true;
    button.replaceChildren();
  }

  async function render(request) {
    if (!unity || !request) return;
    try {
      const identity = await loadGoogle();
      if (active !== request) return;

      identity.initialize({
        client_id: request.clientId,
        nonce: request.nonce,
        auto_select: false,
        ux_mode: "popup",
        callback(response) {
          if (active !== request || typeof response.credential !== "string" || !response.credential) return;
          active = undefined;
          clearButton();
          unity.SendMessage(request.receiver, "ReceiveWebGoogleCredential", response.credential);
        }
      });
      identity.renderButton(button, { type: "standard", theme: "outline", size: "large", locale: "zh-TW" });
      button.hidden = false;
    } catch {
      if (active !== request) return;
      clearButton();
      unity.SendMessage(request.receiver, "OnWebGoogleUnavailable");
    }
  }

  window.LTCWebGoogle = {
    attach(instance) {
      unity = instance;
      render(active);
    },
    show(receiver, clientId, nonce) {
      clearButton();
      active = { receiver, clientId, nonce };
      render(active);
    },
    hide(receiver) {
      if (active?.receiver !== receiver) return;
      active = undefined;
      clearButton();
    }
  };
})();
