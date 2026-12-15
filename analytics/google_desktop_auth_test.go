package analytics

import (
	"context"
	"io"
	"net/http"
	"strings"
	"testing"

	"encore.dev/beta/errs"
)

type googleTokenTestTransport func(*http.Request) (*http.Response, error)

func (f googleTokenTestTransport) RoundTrip(req *http.Request) (*http.Response, error) {
	return f(req)
}

func TestExchangeGoogleDesktopCode(t *testing.T) {
	input := &GoogleDesktopSignInRequest{
		AuthorizationCode: "test/code",
		CodeVerifier:      strings.Repeat("x", 64),
		RedirectURI:       "http://localhost:5000/",
	}
	for _, test := range []struct {
		name   string
		status int
		body   string
		code   errs.ErrCode
	}{
		{"valid", http.StatusOK, `{"id_token":"test-id-token","access_token":"unused"}`, errs.OK},
		{"expired", http.StatusBadRequest, `{"error":"invalid_grant","error_description":"private-response"}`, errs.Unauthenticated},
		{"upstream failure", http.StatusBadRequest, `{"error":"invalid_client","error_description":"private-response"}`, errs.Unavailable},
		{"missing ID token", http.StatusOK, `{"access_token":"private-response"}`, errs.Unavailable},
	} {
		t.Run(test.name, func(t *testing.T) {
			client := &http.Client{Transport: googleTokenTestTransport(func(request *http.Request) (*http.Response, error) {
				if request.URL.String() != googleTokenEndpoint || request.Method != http.MethodPost {
					t.Fatal("unexpected Google exchange request")
				}
				if err := request.ParseForm(); err != nil {
					t.Fatal(err)
				}
				expected := map[string]string{
					"client_id": desktopGoogleClientID, "client_secret": "test-secret",
					"code": input.AuthorizationCode, "code_verifier": input.CodeVerifier,
					"redirect_uri": input.RedirectURI, "grant_type": "authorization_code",
				}
				for key, value := range expected {
					if request.PostForm.Get(key) != value {
						t.Errorf("unexpected %s", key)
					}
				}
				return &http.Response{StatusCode: test.status, Body: io.NopCloser(strings.NewReader(test.body))}, nil
			})}
			token, err := exchangeGoogleDesktopCode(context.Background(), client, input, "test-secret")
			if errs.Code(err) != test.code {
				t.Fatalf("exchange returned %v, want %v", err, test.code)
			}
			if test.code == errs.OK && token != "test-id-token" {
				t.Fatal("Google ID token missing")
			}
			if err != nil && strings.Contains(err.Error(), "private-response") {
				t.Fatal("upstream response leaked into error")
			}
		})
	}
}

func TestGoogleDesktopRedirectRequiresLoopback(t *testing.T) {
	for value, allowed := range map[string]bool{
		"http://localhost:5000/":      true,
		"http://127.0.0.1:5001/":      true,
		"http://[::1]:5002/callback/": true,
		"https://localhost:5000/":     false,
		"http://localhost.site/":      false,
		"http://user@localhost/":      false,
		"http://localhost/?":          false,
		"http://localhost/#":          false,
	} {
		if got := isGoogleDesktopRedirect(value); got != allowed {
			t.Errorf("isGoogleDesktopRedirect(%q) = %v, want %v", value, got, allowed)
		}
	}
}
