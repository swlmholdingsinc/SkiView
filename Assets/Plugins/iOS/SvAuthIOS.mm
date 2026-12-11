// Ski View · hold item 11 · Sign in with Apple (AuthenticationServices) + ASWebAuthenticationSession for the
// backend-run Google sign-in. Results go back to the SvAccounts GameObject via UnitySendMessage.
#import <AuthenticationServices/AuthenticationServices.h>
#import <UIKit/UIKit.h>

extern UIViewController* UnityGetGLViewController(void);
extern "C" void UnitySendMessage(const char* obj, const char* method, const char* msg);

static NSString* SvJson(NSDictionary* d)
{
    NSData* data = [NSJSONSerialization dataWithJSONObject:d options:0 error:nil];
    return data ? [[NSString alloc] initWithData:data encoding:NSUTF8StringEncoding] : @"{\"error\":\"json\"}";
}
static void SvSend(const char* method, NSString* msg)
{
    UnitySendMessage("SvAccounts", method, msg ? [msg UTF8String] : "");
}

@interface SvAuthDelegate : NSObject <ASAuthorizationControllerDelegate, ASAuthorizationControllerPresentationContextProviding, ASWebAuthenticationPresentationContextProviding>
@property (nonatomic, strong) ASWebAuthenticationSession* webSession;
@property (nonatomic, strong) ASAuthorizationController* appleController;
@end

@implementation SvAuthDelegate
- (UIWindow*)anchor
{
    UIViewController* vc = UnityGetGLViewController();
    return vc.view.window;
}
- (ASPresentationAnchor)presentationAnchorForAuthorizationController:(ASAuthorizationController*)controller { return [self anchor]; }
- (ASPresentationAnchor)presentationAnchorForWebAuthenticationSession:(ASWebAuthenticationSession*)session { return [self anchor]; }

- (void)authorizationController:(ASAuthorizationController*)controller didCompleteWithAuthorization:(ASAuthorization*)authorization
{
    self.appleController = nil;
    if (![authorization.credential isKindOfClass:[ASAuthorizationAppleIDCredential class]]) { SvSend("OnAppleNative", SvJson(@{ @"error": @"credential" })); return; }
    ASAuthorizationAppleIDCredential* c = (ASAuthorizationAppleIDCredential*)authorization.credential;
    NSString* idt = c.identityToken ? [[NSString alloc] initWithData:c.identityToken encoding:NSUTF8StringEncoding] : @"";
    NSString* code = c.authorizationCode ? [[NSString alloc] initWithData:c.authorizationCode encoding:NSUTF8StringEncoding] : @"";
    SvSend("OnAppleNative", SvJson(@{ @"idToken": idt ?: @"", @"code": code ?: @"" }));   // no name, no email requested or forwarded
}
- (void)authorizationController:(ASAuthorizationController*)controller didCompleteWithError:(NSError*)error
{
    self.appleController = nil;
    NSString* e = (error.code == ASAuthorizationErrorCanceled) ? @"cancelled" : @"failed";
    SvSend("OnAppleNative", SvJson(@{ @"error": e }));
}
@end

static SvAuthDelegate* gSvAuth = nil;
static SvAuthDelegate* SvAuth(void) { if (!gSvAuth) gSvAuth = [SvAuthDelegate new]; return gSvAuth; }

extern "C" void SvIos_AppleSignIn(const char* nonceSha256Hex)
{
    NSString* nonce = nonceSha256Hex ? [NSString stringWithUTF8String:nonceSha256Hex] : @"";
    dispatch_async(dispatch_get_main_queue(), ^{
        ASAuthorizationAppleIDRequest* req = [[ASAuthorizationAppleIDProvider new] createRequest];
        req.requestedScopes = @[];   // the game never asks for name or email
        req.nonce = nonce;
        ASAuthorizationController* ctl = [[ASAuthorizationController alloc] initWithAuthorizationRequests:@[ req ]];
        ctl.delegate = SvAuth(); ctl.presentationContextProvider = SvAuth();
        SvAuth().appleController = ctl;
        [ctl performRequests];
    });
}

extern "C" void SvIos_WebAuthStart(const char* url, const char* callbackScheme)
{
    NSURL* u = [NSURL URLWithString:[NSString stringWithUTF8String:url ? url : ""]];
    NSString* scheme = [NSString stringWithUTF8String:callbackScheme ? callbackScheme : ""];
    dispatch_async(dispatch_get_main_queue(), ^{
        if (!u) { SvSend("OnIosWebAuth", @"error:bad_url"); return; }
        ASWebAuthenticationSession* s = [[ASWebAuthenticationSession alloc] initWithURL:u callbackURLScheme:scheme completionHandler:^(NSURL* callbackURL, NSError* error) {
            SvAuth().webSession = nil;
            if (error) { SvSend("OnIosWebAuth", error.code == ASWebAuthenticationSessionErrorCodeCanceledLogin ? @"error:cancelled" : @"error:failed"); return; }
            SvSend("OnIosWebAuth", callbackURL.absoluteString ?: @"error:failed");
        }];
        s.presentationContextProvider = SvAuth();
        s.prefersEphemeralWebBrowserSession = NO;
        SvAuth().webSession = s;
        if (![s start]) { SvAuth().webSession = nil; SvSend("OnIosWebAuth", @"error:failed"); }
    });
}
