mergeInto(LibraryManager.library, {
  LTCWebSetTitleVisible: function (visible) {
    if (window.LTCSetTitleVisible) window.LTCSetTitleVisible(!!visible);
  },
  LTCWebShowGoogleButton: function (receiver, clientId, nonce) {
    if (window.LTCWebGoogle) {
      window.LTCWebGoogle.show(UTF8ToString(receiver), UTF8ToString(clientId), UTF8ToString(nonce));
    }
  },
  LTCWebHideGoogleButton: function (receiver) {
    if (window.LTCWebGoogle) window.LTCWebGoogle.hide(UTF8ToString(receiver));
  },
  LTCWebSetReleaseNotesOpen: function (open) {
    var signIn = document.getElementById("google-sign-in");
    if (signIn) signIn.style.visibility = open ? "hidden" : "";
  }
});
