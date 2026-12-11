// Ski View · hold item 11 · WebGL side of the backend-run sign-in (same-tab redirect, PKCE verifier in sessionStorage).
mergeInto(LibraryManager.library, {
  SvWeb_SavePkce: function (p, v, cs) {
    try { sessionStorage.setItem("sv_pkce", JSON.stringify({ p: UTF8ToString(p), v: UTF8ToString(v), cs: UTF8ToString(cs) })); } catch (e) {}
  },
  SvWeb_Redirect: function (u) {
    window.location.assign(UTF8ToString(u));
  },
  SvWeb_ReturnUrl: function () {
    var s = window.location.origin + window.location.pathname;
    var n = lengthBytesUTF8(s) + 1; var b = _malloc(n); stringToUTF8(s, b, n); return b;
  },
  // "h|cs|err|provider|verifier" when the page was opened by the backend's #sv_h=… / #sv_err=… return, else null
  SvWeb_TakeReturn: function () {
    var hash = window.location.hash || "";
    if (hash.indexOf("sv_cs=") < 0) return 0;
    var q = {}; hash.substring(1).split("&").forEach(function (kv) { var i = kv.indexOf("="); if (i > 0) q[kv.substring(0, i)] = decodeURIComponent(kv.substring(i + 1)); });
    var pk = null; try { pk = JSON.parse(sessionStorage.getItem("sv_pkce") || "null"); sessionStorage.removeItem("sv_pkce"); } catch (e) {}
    try { history.replaceState(null, "", window.location.pathname + window.location.search); } catch (e) {}   // drop the one-shot code from the address bar
    if (!pk || pk.cs !== q.sv_cs) return 0;
    var s = [q.sv_h || "", q.sv_cs || "", q.sv_err || "", pk.p || "", pk.v || ""].join("|");
    var n = lengthBytesUTF8(s) + 1; var b = _malloc(n); stringToUTF8(s, b, n); return b;
  }
});
