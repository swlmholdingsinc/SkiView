using System;

namespace SkiView.Accounts
{
    // JsonUtility DTOs that mirror the skiview-accounts Worker API (worker/src/*.js).
    [Serializable] public class SvErrorResp { public string error; }
    [Serializable] public class SvSessionResp { public string accessToken; public string refreshToken; public int expiresIn; public bool isNew; }
    [Serializable] public class SvNonceResp { public string nonce; }
    [Serializable] public class SvRefreshReq { public string refreshToken; }
    [Serializable] public class SvHandoffReq { public string h; public string verifier; }
    [Serializable] public class SvAppleNativeReq { public string idToken; public string code; public string nonce; }
    [Serializable] public class SvAppleNativeResult { public string idToken; public string code; public string error; }
    [Serializable] public class SvHandleReq { public string handle; }
    [Serializable] public class SvBest { public string @event; public string display; public string lake; public long achievedAt; public string review; }
    [Serializable] public class SvMeResp { public string id; public string handle; public long createdAt; public string status; public string[] providers; public SvBest[] best; }

    [Serializable] public class SvSetup { public int rope; public int mph; public string prev; public float kmh; public float ropeM; public float rampM; }
    [Serializable] public class SvStartReq { public string @event; public string lake; public string platform; public string build; public string mode; public SvSetup setup; public SvIntegrityBody integrity; }
    [Serializable] public class SvTicketResp { public string ticket; public long issuedAt; public string seed; public string integrity; public string integrityReason; }

    [Serializable] public class SvJumpPass { public string kind; public float dist; }
    [Serializable]
    public class SvResult
    {
        // slalom
        public int rope; public float buoys; public int mph; public bool clean; public bool entryGate;
        // trick
        public int points; public string[] pass1 = new string[0]; public string[] pass2 = new string[0]; public float kmh; public float ropeM;
        // jump
        public float bestM; public SvJumpPass[] passes = new SvJumpPass[0]; public float rampM;
    }
    [Serializable] public class SvFlags { public bool autopilot, tutorial, challenge, clinic, debugArgs, timeScale, offline; }
    [Serializable] public class SvSubmitReq { public string ticket; public SvResult result; public string log; public SvFlags flags; public string seed; public SvIntegrityBody integrity; }
    [Serializable] public class SvSubmitResp { public string verdict; public string reason; public string display; public bool newBest; public int rank; public string review; public string integrity; public string integrityReason; }

    [Serializable] public class SvLbRow { public int rank; public string handle; public string display; public string lake; public long achievedAt; public string review; public bool me;
        // SKIVIEW_LB_LEGAL v2: opaque server player id (Report / Block target it, never the name); vf = operator verified this name. Response-only fields, never sent; inert with the flag off.
        public string pid; public bool vf;
    }
    [Serializable] public class SvLbResp { public string @event; public SvLbRow[] rows; public SvLbRow me; public long generatedAt; }

    [Serializable] public class SvIntegrityChallenge { public string challenge; public int expiresIn; }
    [Serializable] public class SvIntegrityAttestReq { public string keyId; public string attestation; public string challenge; }
    [Serializable] public class SvIntegrityBody { public string typ; public string keyId; public string attestation; public string assertion; public string challenge; public string token; public string nonce; }
#if SKIVIEW_PRIZE
    [Serializable] public class SvClaimReq { public string ticket; public SvIntegrityBody integrity; }
    [Serializable] public class SvClaimResp { public string claim; public string status; public string replay; public string display; public string review; public string error; }
#endif

    /// <summary>sol-211: POST /report body (privacy-209 report.js). Guests allowed (no auth).</summary>
    [Serializable] public class SvReportReq { public string @event; public string handle; public string reason; public string comment; }
    [Serializable] public class SvReportResp { public bool received; public string id; public string error; }
}

