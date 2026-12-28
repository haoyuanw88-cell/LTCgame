package analytics

import (
	"context"
	"encoding/json"
	"io"
	"net/http"
	"net/url"
	"regexp"
	"strings"
	"time"

	"encore.dev/beta/errs"
)

const (
	desktopGoogleClientID = "98012268898-26ds8midq2tmtfndj3p11sjaunkl1ub9.apps.googleusercontent.com"
	googleTokenEndpoint   = "https://oauth2.googleapis.com/token"
)

var (
	desktopPKCEVerifier = regexp.MustCompile(`^[A-Za-z0-9._~-]{43,128}$`)
	desktopGoogleHTTP   = &http.Client{
		Timeout: 10 * time.Second,
		CheckRedirect: func(*http.Request, []*http.Request) error {
			return http.ErrUseLastResponse
		},
	}
)

type GoogleDesktopSignInRequest struct {
	GuestSessionToken string `json:"guestSessionToken" encore:"sensitive"`
	AuthorizationCode string `json:"authorizationCode" encore:"sensitive"`
	CodeVerifier      string `json:"codeVerifier" encore:"sensitive"`
	RedirectURI       string `json:"redirectUri"`
	Nonce             string `json:"nonce" encore:"sensitive"`
	InstallationUID   string `json:"installationUid" encore:"sensitive"`
	ExpectedPlayerID  string `json:"expectedPlayerId" encore:"sensitive"`
	DisplayName       string `json:"displayName" encore:"sensitive"`
}

// GoogleDesktopSignIn exchanges a desktop authorization code and returns an LTC session.
//
//encore:api public method=POST path=/api/v2/auth/google/desktop
func GoogleDesktopSignIn(ctx context.Context, p *GoogleDesktopSignInRequest) (*PlayerSessionResponse, error) {
	if p == nil {
		return nil, invalidArgument("request body is required")
	}
	signIn := &GoogleSignInRequest{
		Nonce: p.Nonce, InstallationUID: p.InstallationUID,
		ExpectedPlayerID: p.ExpectedPlayerID, DisplayName: p.DisplayName,
		GuestSessionToken: p.GuestSessionToken,
	}
	if err := validateGoogleSignInFields(signIn); err != nil {
		return nil, err
	}
	if p.AuthorizationCode == "" || len(p.AuthorizationCode) > 4096 ||
		strings.TrimSpace(p.AuthorizationCode) != p.AuthorizationCode {
		return nil, invalidArgument("authorization code is invalid")
	}
	if !desktopPKCEVerifier.MatchString(p.CodeVerifier) {
		return nil, invalidArgument("PKCE verifier is invalid")
	}
	if !isGoogleDesktopRedirect(p.RedirectURI) {
		return nil, invalidArgument("desktop redirect URI is invalid")
	}

	idToken, err := exchangeGoogleDesktopCode(ctx, desktopGoogleHTTP, p, secrets.DesktopGoogleClientSecret)
	if err != nil {
		return nil, err
	}
	signIn.IDToken = idToken
	return googleSignIn(ctx, signIn, desktopGoogleClientID)
}

func isGoogleDesktopRedirect(value string) bool {
	if len(value) > 256 {
		return false
	}
	uri, err := url.Parse(value)
	if err != nil || uri.Scheme != "http" || uri.User != nil || uri.ForceQuery ||
		uri.RawQuery != "" || strings.Contains(value, "#") || !strings.HasSuffix(uri.EscapedPath(), "/") {
		return false
	}
	switch uri.Hostname() {
	case "localhost", "127.0.0.1", "::1":
		return true
	default:
		return false
	}
}

func exchangeGoogleDesktopCode(ctx context.Context, client *http.Client, p *GoogleDesktopSignInRequest, secret string) (string, error) {
	if strings.TrimSpace(secret) == "" {
		return "", &errs.Error{Code: errs.Unavailable, Message: "Google desktop sign-in is not configured"}
	}

	form := url.Values{
		"client_id":     {desktopGoogleClientID},
		"client_secret": {secret},
		"code":          {p.AuthorizationCode},
		"code_verifier": {p.CodeVerifier},
		"grant_type":    {"authorization_code"},
		"redirect_uri":  {p.RedirectURI},
	}
	request, err := http.NewRequestWithContext(ctx, http.MethodPost, googleTokenEndpoint, strings.NewReader(form.Encode()))
	if err != nil {
		return "", &errs.Error{Code: errs.Internal, Message: "could not prepare Google token exchange"}
	}
	request.Header.Set("Content-Type", "application/x-www-form-urlencoded")
	request.Header.Set("Accept", "application/json")
	response, err := client.Do(request)
	if err != nil {
		return "", &errs.Error{Code: errs.Unavailable, Message: "Google token exchange is unavailable"}
	}
	defer response.Body.Close()

	// Google responses can contain tokens and diagnostic details. Do not return
	// or log the upstream body.
	var result struct {
		IDToken string `json:"id_token"`
		Error   string `json:"error"`
	}
	err = json.NewDecoder(io.LimitReader(response.Body, 64<<10)).Decode(&result)
	if response.StatusCode == http.StatusBadRequest && err == nil && result.Error == "invalid_grant" {
		return "", unauthenticated("Google authorization expired or is invalid")
	}
	if response.StatusCode != http.StatusOK || err != nil || result.IDToken == "" {
		return "", &errs.Error{Code: errs.Unavailable, Message: "Google token exchange did not complete"}
	}
	return result.IDToken, nil
}
