package tw.edu.ncut.ltcgame.auth;

import android.app.Activity;
import android.content.MutableContextWrapper;
import android.os.CancellationSignal;
import android.util.Log;
import androidx.annotation.Keep;
import androidx.credentials.Credential;
import androidx.credentials.CredentialManager;
import androidx.credentials.CredentialManagerCallback;
import androidx.credentials.CustomCredential;
import androidx.credentials.GetCredentialRequest;
import androidx.credentials.GetCredentialResponse;
import androidx.credentials.exceptions.GetCredentialCancellationException;
import androidx.credentials.exceptions.GetCredentialException;
import androidx.credentials.exceptions.GetCredentialProviderConfigurationException;
import androidx.credentials.exceptions.GetCredentialUnsupportedException;
import androidx.credentials.exceptions.NoCredentialException;
import com.google.android.libraries.identity.googleid.GoogleIdTokenCredential;
import com.google.android.libraries.identity.googleid.GetSignInWithGoogleOption;

@Keep
public final class GoogleSignInBridge {
    private static final String TAG = "LTCGoogleSignIn";

    @Keep
    public interface Callback {
        void onToken(String idToken);
        void onError(String reason);
    }

    private GoogleSignInBridge() {
    }

    public static void signIn(Activity activity, String serverClientId, String nonce,
                              CancellationSignal cancellation, Callback callback) {
        activity.runOnUiThread(() -> {
            if (cancellation.isCanceled()) return;
            try {
                GetSignInWithGoogleOption option = new GetSignInWithGoogleOption.Builder(serverClientId)
                        .setNonce(nonce)
                        .build();
                GetCredentialRequest request = new GetCredentialRequest.Builder()
                        .addCredentialOption(option)
                        .build();
                CredentialManager.create(activity.getApplicationContext()).getCredentialAsync(
                        new MutableContextWrapper(activity), request, cancellation, activity::runOnUiThread,
                        new CredentialManagerCallback<GetCredentialResponse, GetCredentialException>() {
                            @Override
                            public void onResult(GetCredentialResponse result) {
                                if (cancellation.isCanceled()) return;
                                Credential credential = result.getCredential();
                                if (!(credential instanceof CustomCredential) ||
                                        !GoogleIdTokenCredential.TYPE_GOOGLE_ID_TOKEN_CREDENTIAL.equals(credential.getType())) {
                                    callback.onError("unexpected_credential");
                                    return;
                                }
                                GoogleIdTokenCredential token;
                                try {
                                    token = GoogleIdTokenCredential.createFrom(credential.getData());
                                } catch (RuntimeException error) {
                                    Log.w(TAG, "Could not parse Google credential: " + error.getClass().getSimpleName());
                                    callback.onError("unexpected_credential");
                                    return;
                                }
                                callback.onToken(token.getIdToken());
                            }

                            @Override
                            public void onError(GetCredentialException error) {
                                if (cancellation.isCanceled()) return;
                                Log.i(TAG, "Credential request ended: " + error.getClass().getSimpleName());
                                callback.onError(errorReason(error));
                            }
                        });
            } catch (RuntimeException error) {
                Log.w(TAG, "Could not start Credential Manager: " + error.getClass().getSimpleName());
                callback.onError("unavailable");
            }
        });
    }

    private static String errorReason(GetCredentialException error) {
        if (error instanceof GetCredentialCancellationException) return "cancelled";
        if (error instanceof NoCredentialException) return "no_credential";
        if (error instanceof GetCredentialProviderConfigurationException ||
                error instanceof GetCredentialUnsupportedException) return "unavailable";
        return "failed";
    }
}
