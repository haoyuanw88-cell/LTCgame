package analytics

import (
	"context"
	"crypto/hmac"
	"crypto/rand"
	"crypto/sha256"
	"encoding/base64"
	"encoding/json"
	"errors"
	"fmt"
	"html/template"
	"net/http"
	"strings"
	"time"

	"encore.dev/storage/sqldb"
	"google.golang.org/api/idtoken"
)

const (
	adminGoogleClientID    = "969364101892-1nvsfsd5immh713adnn04l87ss9vfo60.apps.googleusercontent.com"
	adminSessionCookieName = "ltc_admin_session"
	adminNonceCookieName   = "ltc_admin_nonce"
	adminSessionLifetime   = 8 * time.Hour
	adminNonceLifetime     = 10 * time.Minute
)

var allowedAdminEmails = map[string]struct{}{
	"lizhangyi01@gmail.com": {},
	"haoyuanw88@gmail.com":  {},
}

type adminSession struct {
	Email     string `json:"email"`
	Subject   string `json:"sub"`
	ExpiresAt int64  `json:"exp"`
}

type adminLoginPageData struct {
	ClientID string
	Nonce    string
}

type adminGoogleLoginRequest struct {
	Credential string `json:"credential"`
}

// AdminLogin renders a dedicated Google sign-in page. It does not expose the
// allow-list and never receives or stores a Google password.
//
//encore:api public raw method=GET path=/admin/login
func AdminLogin(w http.ResponseWriter, req *http.Request) {
	setAdminSecurityHeaders(w, true)
	if _, err := adminSessionFromRequest(req); err == nil {
		http.Redirect(w, req, "/admin/dashboard", http.StatusSeeOther)
		return
	}

	nonce, err := randomURLToken(32)
	if err != nil {
		http.Error(w, "login is temporarily unavailable", http.StatusInternalServerError)
		return
	}
	http.SetCookie(w, &http.Cookie{
		Name:     adminNonceCookieName,
		Value:    nonce,
		Path:     "/",
		MaxAge:   int(adminNonceLifetime.Seconds()),
		HttpOnly: true,
		Secure:   secureCookieForRequest(req),
		SameSite: http.SameSiteLaxMode,
	})
	if err = adminLoginTemplate.Execute(w, adminLoginPageData{ClientID: adminGoogleClientID, Nonce: nonce}); err != nil {
		http.Error(w, "login page render failed", http.StatusInternalServerError)
	}
}

// AdminGoogleLogin validates Google's signature, audience, expiry, nonce and
// verified email before issuing an application-owned admin session cookie.
//
//encore:api public raw method=POST path=/api/v1/admin/auth/google
func AdminGoogleLogin(w http.ResponseWriter, req *http.Request) {
	setAdminSecurityHeaders(w, false)
	w.Header().Set("Content-Type", "application/json; charset=utf-8")
	req.Body = http.MaxBytesReader(w, req.Body, 16<<10)
	defer req.Body.Close()

	var input adminGoogleLoginRequest
	decoder := json.NewDecoder(req.Body)
	decoder.DisallowUnknownFields()
	if err := decoder.Decode(&input); err != nil || strings.TrimSpace(input.Credential) == "" {
		writeAdminJSONError(w, http.StatusBadRequest, "登入資料格式不正確")
		return
	}

	nonceCookie, err := req.Cookie(adminNonceCookieName)
	if err != nil || len(nonceCookie.Value) < 32 {
		writeAdminJSONError(w, http.StatusUnauthorized, "登入驗證已逾時，請重新整理後再試")
		return
	}

	payload, err := idtoken.Validate(req.Context(), strings.TrimSpace(input.Credential), adminGoogleClientID)
	if err != nil || payload.Subject == "" {
		writeAdminJSONError(w, http.StatusUnauthorized, "Google 身分驗證失敗")
		return
	}
	if tokenNonce, _ := payload.Claims["nonce"].(string); tokenNonce == "" || !hmac.Equal([]byte(tokenNonce), []byte(nonceCookie.Value)) {
		writeAdminJSONError(w, http.StatusUnauthorized, "登入安全驗證不一致")
		return
	}
	email, _ := payload.Claims["email"].(string)
	email = normalizeAdminEmail(email)
	verified, _ := payload.Claims["email_verified"].(bool)
	allowed, err := isAllowedAdminSignIn(req.Context(), email)
	if err != nil {
		writeAdminJSONError(w, http.StatusInternalServerError, "無法確認後台權限")
		return
	}
	if !verified || !allowed {
		writeAdminJSONError(w, http.StatusForbidden, "此 Google 帳號沒有後台權限")
		return
	}

	expiresAt := time.Now().UTC().Add(adminSessionLifetime)
	token, err := issueAdminSession(adminSession{Email: email, Subject: payload.Subject, ExpiresAt: expiresAt.Unix()})
	if err != nil {
		writeAdminJSONError(w, http.StatusInternalServerError, "無法建立安全登入狀態")
		return
	}
	http.SetCookie(w, &http.Cookie{
		Name:     adminSessionCookieName,
		Value:    token,
		Path:     "/",
		MaxAge:   int(adminSessionLifetime.Seconds()),
		HttpOnly: true,
		Secure:   secureCookieForRequest(req),
		SameSite: http.SameSiteStrictMode,
	})
	clearAdminNonceCookie(w, req)
	w.WriteHeader(http.StatusOK)
	_, _ = w.Write([]byte(`{"ok":true,"redirect":"/admin/dashboard"}`))
}

// AdminLogout clears the application session. Google credentials are never
// stored, so no Google token needs to be revoked by this application.
//
//encore:api public raw method=POST path=/api/v1/admin/auth/logout
func AdminLogout(w http.ResponseWriter, req *http.Request) {
	setAdminSecurityHeaders(w, false)
	http.SetCookie(w, &http.Cookie{
		Name:     adminSessionCookieName,
		Value:    "",
		Path:     "/",
		MaxAge:   -1,
		HttpOnly: true,
		Secure:   secureCookieForRequest(req),
		SameSite: http.SameSiteStrictMode,
	})
	w.Header().Set("Content-Type", "application/json; charset=utf-8")
	_, _ = w.Write([]byte(`{"ok":true}`))
}

func adminSessionFromRequest(req *http.Request) (*adminSession, error) {
	cookie, err := req.Cookie(adminSessionCookieName)
	if err != nil {
		return nil, err
	}
	return verifyAdminSession(cookie.Value, time.Now().UTC())
}

func requireAdminCookieHeader(cookieHeader string) (*adminSession, error) {
	req := &http.Request{Header: make(http.Header)}
	req.Header.Set("Cookie", cookieHeader)
	return adminSessionFromRequest(req)
}

func issueAdminSession(session adminSession) (string, error) {
	if len(secrets.AdminSessionKey) < 32 {
		return "", fmt.Errorf("admin session key is not configured securely")
	}
	session.Email = normalizeAdminEmail(session.Email)
	if _, err := normalizeAdminGoogleEmail(session.Email); err != nil || session.Subject == "" || session.ExpiresAt <= time.Now().Unix() {
		return "", fmt.Errorf("invalid admin session")
	}
	payload, err := json.Marshal(session)
	if err != nil {
		return "", err
	}
	encoded := base64.RawURLEncoding.EncodeToString(payload)
	return encoded + "." + signAdminSession(encoded), nil
}

func verifyAdminSession(token string, now time.Time) (*adminSession, error) {
	if len(secrets.AdminSessionKey) < 32 {
		return nil, fmt.Errorf("admin session key is not configured securely")
	}
	parts := strings.Split(token, ".")
	if len(parts) != 2 || parts[0] == "" || parts[1] == "" {
		return nil, fmt.Errorf("invalid admin session format")
	}
	expected, err := base64.RawURLEncoding.DecodeString(signAdminSession(parts[0]))
	if err != nil {
		return nil, err
	}
	actual, err := base64.RawURLEncoding.DecodeString(parts[1])
	if err != nil || !hmac.Equal(expected, actual) {
		return nil, fmt.Errorf("invalid admin session signature")
	}
	payload, err := base64.RawURLEncoding.DecodeString(parts[0])
	if err != nil {
		return nil, err
	}
	var session adminSession
	if err = json.Unmarshal(payload, &session); err != nil {
		return nil, err
	}
	session.Email = normalizeAdminEmail(session.Email)
	if _, err = normalizeAdminGoogleEmail(session.Email); err != nil || session.Subject == "" || now.Unix() >= session.ExpiresAt {
		return nil, fmt.Errorf("expired or unauthorized admin session")
	}
	return &session, nil
}

func signAdminSession(payload string) string {
	mac := hmac.New(sha256.New, []byte(secrets.AdminSessionKey))
	_, _ = mac.Write([]byte("ltc-admin-v1:" + payload))
	return base64.RawURLEncoding.EncodeToString(mac.Sum(nil))
}

func normalizeAdminEmail(email string) string {
	return strings.ToLower(strings.TrimSpace(email))
}

func isAllowedAdminEmail(email string) bool {
	_, ok := allowedAdminEmails[normalizeAdminEmail(email)]
	return ok
}

func isAllowedAdminSignIn(ctx context.Context, email string) (bool, error) {
	email = normalizeAdminEmail(email)
	if isAllowedAdminEmail(email) {
		return true, nil
	}
	var allowed bool
	err := db.QueryRow(ctx, `
		SELECT is_active
		FROM admin_user
		WHERE email_norm = $1
	`, email).Scan(&allowed)
	if errors.Is(err, sqldb.ErrNoRows) {
		return false, nil
	}
	if err != nil {
		return false, err
	}
	return allowed, nil
}

func randomURLToken(byteLength int) (string, error) {
	value := make([]byte, byteLength)
	if _, err := rand.Read(value); err != nil {
		return "", err
	}
	return base64.RawURLEncoding.EncodeToString(value), nil
}

func clearAdminNonceCookie(w http.ResponseWriter, req *http.Request) {
	http.SetCookie(w, &http.Cookie{
		Name:     adminNonceCookieName,
		Value:    "",
		Path:     "/",
		MaxAge:   -1,
		HttpOnly: true,
		Secure:   secureCookieForRequest(req),
		SameSite: http.SameSiteLaxMode,
	})
}

func secureCookieForRequest(req *http.Request) bool {
	host := strings.ToLower(req.Host)
	return !strings.HasPrefix(host, "localhost") && !strings.HasPrefix(host, "127.0.0.1")
}

func setAdminSecurityHeaders(w http.ResponseWriter, googleLoginPage bool) {
	w.Header().Set("Cache-Control", "no-store")
	w.Header().Set("X-Content-Type-Options", "nosniff")
	w.Header().Set("X-Frame-Options", "DENY")
	w.Header().Set("Referrer-Policy", "no-referrer")
	w.Header().Set("Permissions-Policy", "camera=(), microphone=(), geolocation=()")
	if googleLoginPage {
		w.Header().Set("Content-Security-Policy", "default-src 'self'; script-src 'self' 'unsafe-inline' https://accounts.google.com/gsi/client; frame-src https://accounts.google.com/; connect-src 'self' https://accounts.google.com/gsi/; style-src 'self' 'unsafe-inline' https://accounts.google.com/gsi/style; img-src 'self' data:; base-uri 'none'; form-action 'self'; frame-ancestors 'none'")
		return
	}
	w.Header().Set("Content-Security-Policy", "default-src 'none'; frame-ancestors 'none'; base-uri 'none'")
}

func writeAdminJSONError(w http.ResponseWriter, status int, message string) {
	w.WriteHeader(status)
	_ = json.NewEncoder(w).Encode(map[string]interface{}{"ok": false, "error": message})
}

var adminLoginTemplate = template.Must(template.New("admin-login").Parse(adminLoginHTML))

const adminLoginHTML = `<!doctype html>
<html lang="zh-Hant">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<title>LTC 後台管理員登入</title>
<script src="https://accounts.google.com/gsi/client" async defer></script>
<style>
:root{--bg:#eef4f1;--card:#fff;--ink:#1f3438;--muted:#65777b;--primary:#24786f;--line:#d9e4e1;--danger:#a33f3f}*{box-sizing:border-box}body{margin:0;min-height:100vh;display:grid;place-items:center;padding:24px;background:radial-gradient(circle at top,#f8fbf9 0,#e7f1ed 55%,#dce9e5 100%);color:var(--ink);font-family:"Microsoft JhengHei","Noto Sans TC",system-ui,sans-serif}.card{width:min(460px,100%);background:var(--card);border:1px solid var(--line);border-radius:18px;box-shadow:0 22px 70px rgba(23,55,52,.13);padding:38px}.mark{width:62px;height:62px;margin:0 auto 18px;border-radius:18px;display:grid;place-items:center;background:var(--primary);color:#fff;font-size:27px;font-weight:900}h1{text-align:center;font-size:25px;margin:0 0 9px}.sub{text-align:center;color:var(--muted);line-height:1.7;margin:0 0 28px}.google-wrap{min-height:44px;display:grid;place-items:center}.status{display:none;margin-top:18px;padding:12px;border-radius:10px;background:#f9eeee;color:var(--danger);font-weight:700;line-height:1.5;text-align:center}.security{border-top:1px solid var(--line);margin-top:28px;padding-top:20px;color:var(--muted);font-size:13px;line-height:1.7}.security strong{color:var(--ink)}
</style>
</head>
<body>
<main class="card">
  <div class="mark">LTC</div>
  <h1>後台管理員登入</h1>
  <p class="sub">請使用已授權的 Google 帳號登入。<br>一般玩家無法進入管理後台。</p>
  <div class="google-wrap"><div id="googleButton"></div></div>
  <div class="status" id="status" role="alert"></div>
  <div class="security"><strong>安全說明</strong><br>系統不會取得或保存您的 Google 密碼；登入憑證只用於伺服器端身分驗證。</div>
</main>
<script>
const statusBox=document.getElementById('status');
function showError(message){statusBox.textContent=message;statusBox.style.display='block'}
async function handleGoogleCredential(response){
  statusBox.style.display='none';
  try{
    const result=await fetch('/api/v1/admin/auth/google',{method:'POST',credentials:'same-origin',headers:{'Content-Type':'application/json'},body:JSON.stringify({credential:response.credential})});
    const body=await result.json();
    if(!result.ok)throw new Error(body.error||'登入失敗');
    window.location.replace(body.redirect||'/admin/dashboard');
  }catch(error){showError(error.message||'登入失敗，請稍後再試')}
}
window.onload=function(){
  google.accounts.id.initialize({client_id:'{{.ClientID}}',callback:handleGoogleCredential,nonce:'{{.Nonce}}',auto_select:false,cancel_on_tap_outside:true});
  google.accounts.id.renderButton(document.getElementById('googleButton'),{theme:'outline',size:'large',shape:'rectangular',text:'signin_with',locale:'zh_TW',width:340});
};
</script>
</body>
</html>`
