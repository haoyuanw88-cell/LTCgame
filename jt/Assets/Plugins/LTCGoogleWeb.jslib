mergeInto(LibraryManager.library, {
  LTCWebShowGoogleButton: function (receiver, clientId, nonce) {
    if (window.LTCWebGoogle) {
      window.LTCWebGoogle.show(UTF8ToString(receiver), UTF8ToString(clientId), UTF8ToString(nonce));
    }
  },
  LTCWebHideGoogleButton: function (receiver) {
    if (window.LTCWebGoogle) window.LTCWebGoogle.hide(UTF8ToString(receiver));
  }
});
