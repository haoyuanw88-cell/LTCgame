#import <GoogleSignIn/GIDGoogleUser.h>
#import <GoogleSignIn/GIDSignIn.h>
#import <GoogleSignIn/GIDSignInResult.h>
#import <GoogleSignIn/GIDToken.h>
#import "UnityAppController.h"
#import "Unity/UnityInterface.h"

@interface LTCGoogleSignInAppController : UnityAppController
@end

@implementation LTCGoogleSignInAppController

- (BOOL)application:(UIApplication *)application
            openURL:(NSURL *)url
            options:(NSDictionary<UIApplicationOpenURLOptionsKey, id> *)options {
    if ([[GIDSignIn sharedInstance] handleURL:url]) {
        return YES;
    }
    return [super application:application openURL:url options:options];
}

@end

IMPL_APP_CONTROLLER_SUBCLASS(LTCGoogleSignInAppController)

// Keep the callback status values in sync with IosLoginResult in GoogleLoginIos.cs.
enum LTCGoogleSignInResult : int {
    LTCGoogleSignInSuccess,
    LTCGoogleSignInCancelled,
    LTCGoogleSignInUnavailable,
    LTCGoogleSignInFailed
};

typedef void (*LTCGoogleSignInCallback)(int, LTCGoogleSignInResult, const char *);

extern "C" void LTCGoogleSignInIOS(int requestId, const char *rawNonce,
                                  LTCGoogleSignInCallback callback) {
    NSString *nonce = rawNonce != nullptr ? [NSString stringWithUTF8String:rawNonce] : nil;
    dispatch_async(dispatch_get_main_queue(), ^{
        UIViewController *controller = UnityGetGLViewController();
        GIDSignIn *signIn = [GIDSignIn sharedInstance];
        if (controller == nil || nonce.length == 0 || signIn.configuration == nil) {
            callback(requestId, LTCGoogleSignInUnavailable, nullptr);
            return;
        }

        [signIn signInWithPresentingViewController:controller
                                             hint:nil
                                 additionalScopes:nil
                                            nonce:nonce
                                       completion:^(GIDSignInResult *result, NSError *error) {
            if (error != nil) {
                BOOL cancelled = [error.domain isEqualToString:kGIDSignInErrorDomain] &&
                                 error.code == kGIDSignInErrorCodeCanceled;
                callback(requestId, cancelled ? LTCGoogleSignInCancelled : LTCGoogleSignInFailed, nullptr);
                return;
            }

            NSString *token = result.user.idToken.tokenString;
            if (token.length == 0) {
                callback(requestId, LTCGoogleSignInFailed, nullptr);
                return;
            }
            callback(requestId, LTCGoogleSignInSuccess, token.UTF8String);
        }];
    });
}
