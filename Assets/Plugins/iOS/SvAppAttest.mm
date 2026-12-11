#import <DeviceCheck/DeviceCheck.h>
#import <CommonCrypto/CommonDigest.h>
#import <Foundation/Foundation.h>

#if defined(__cplusplus)
extern "C" {
#endif
void UnitySendMessage(const char *obj, const char *method, const char *msg);
#if defined(__cplusplus)
}
#endif

static NSString *const kKeyPref = @"SvAppAttestKeyId";

static NSString *SvString(const char *s) {
    return s ? [NSString stringWithUTF8String:s] : @"";
}

static NSData *SvSha256String(NSString *s) {
    const char *c = s.UTF8String ?: "";
    unsigned char hash[CC_SHA256_DIGEST_LENGTH];
    CC_SHA256(c, (CC_LONG)strlen(c), hash);
    return [NSData dataWithBytes:hash length:CC_SHA256_DIGEST_LENGTH];
}

static void SvSend(const char *go, const char *method, NSString *msg) {
    UnitySendMessage(go, method, msg.UTF8String ?: "");
}

static int SvCopy(NSString *s, char *buf, int buflen) {
    if (!buf || buflen <= 0) return 0;
    const char *c = s.UTF8String ?: "";
    size_t n = strlen(c);
    if (n >= (size_t)buflen) n = (size_t)buflen - 1;
    memcpy(buf, c, n);
    buf[n] = 0;
    return (int)n;
}

extern "C" int SvAppAttestAvailable(void) {
    if (@available(iOS 14.0, *)) return [DCAppAttestService sharedService].isSupported ? 1 : 0;
    return 0;
}

extern "C" int SvAppAttestGetKeyId(char *buf, int buflen) {
    NSString *k = [[NSUserDefaults standardUserDefaults] stringForKey:kKeyPref] ?: @"";
    return SvCopy(k, buf, buflen);
}

extern "C" void SvAppAttestGenerateKey(const char *gameObject, const char *method) {
    NSString *go = SvString(gameObject), *m = SvString(method);
    if (@available(iOS 14.0, *)) {
        NSString *existing = [[NSUserDefaults standardUserDefaults] stringForKey:kKeyPref];
        if (existing.length) { SvSend(gameObject, method, existing); return; }
        [[DCAppAttestService sharedService] generateKeyWithCompletionHandler:^(NSString *keyId, NSError *error) {
            if (error || keyId.length == 0) {
                SvSend(gameObject, method, [NSString stringWithFormat:@"error:%@", error.localizedDescription ?: @"generate"]);
                return;
            }
            [[NSUserDefaults standardUserDefaults] setObject:keyId forKey:kKeyPref];
            [[NSUserDefaults standardUserDefaults] synchronize];
            SvSend(gameObject, method, keyId);
        }];
    } else {
        SvSend(gameObject, method, @"error:unsupported");
    }
}

// challenge / bind is the exact UTF-8 string the worker hashes (hex challenge or ticket:seed).
extern "C" void SvAppAttestAttest(const char *challenge, const char *gameObject, const char *method) {
    NSString *ch = SvString(challenge), *go = SvString(gameObject), *m = SvString(method);
    NSString *keyId = [[NSUserDefaults standardUserDefaults] stringForKey:kKeyPref];
    if (keyId.length == 0) { SvSend(gameObject, method, @"error:no_key"); return; }
    if (@available(iOS 14.0, *)) {
        NSData *hash = SvSha256String(ch);
        [[DCAppAttestService sharedService] attestKey:keyId clientDataHash:hash completionHandler:^(NSData *attestation, NSError *error) {
            if (error || attestation.length == 0) {
                SvSend(gameObject, method, [NSString stringWithFormat:@"error:%@", error.localizedDescription ?: @"attest"]);
                return;
            }
            SvSend(gameObject, method, [attestation base64EncodedStringWithOptions:0]);
        }];
    } else {
        SvSend(gameObject, method, @"error:unsupported");
    }
}

extern "C" void SvAppAttestAssert(const char *bind, const char *gameObject, const char *method) {
    NSString *b = SvString(bind);
    NSString *keyId = [[NSUserDefaults standardUserDefaults] stringForKey:kKeyPref];
    if (keyId.length == 0) { SvSend(gameObject, method, @"error:no_key"); return; }
    if (@available(iOS 14.0, *)) {
        NSData *hash = SvSha256String(b);
        [[DCAppAttestService sharedService] generateAssertion:keyId clientDataHash:hash completionHandler:^(NSData *assertion, NSError *error) {
            if (error || assertion.length == 0) {
                SvSend(gameObject, method, [NSString stringWithFormat:@"error:%@", error.localizedDescription ?: @"assert"]);
                return;
            }
            SvSend(gameObject, method, [assertion base64EncodedStringWithOptions:0]);
        }];
    } else {
        SvSend(gameObject, method, @"error:unsupported");
    }
}
