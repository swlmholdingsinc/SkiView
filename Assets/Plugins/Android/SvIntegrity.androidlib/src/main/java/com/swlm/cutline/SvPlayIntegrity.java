package com.swlm.cutline;

import android.app.Activity;
import com.google.android.play.core.integrity.IntegrityManager;
import com.google.android.play.core.integrity.IntegrityManagerFactory;
import com.google.android.play.core.integrity.IntegrityTokenRequest;
import com.unity3d.player.UnityPlayer;

/** Standard Play Integrity request. The nonce is the same bind string the worker verifies (challenge or ticket:seed). */
public final class SvPlayIntegrity {
    private SvPlayIntegrity() {}

    public static void request(final Activity act, final String nonce, final String gameObject, final String method) {
        if (act == null || nonce == null || gameObject == null || method == null) {
            UnityPlayer.UnitySendMessage(gameObject != null ? gameObject : "SvIntegrity", method != null ? method : "OnNative", "error:bad_args");
            return;
        }
        act.runOnUiThread(() -> {
            try {
                IntegrityManager im = IntegrityManagerFactory.create(act.getApplicationContext());
                IntegrityTokenRequest req = IntegrityTokenRequest.builder().setNonce(nonce).build();
                im.requestIntegrityToken(req)
                    .addOnSuccessListener(resp -> UnityPlayer.UnitySendMessage(gameObject, method, resp.token()))
                    .addOnFailureListener(e -> UnityPlayer.UnitySendMessage(gameObject, method, "error:" + (e.getMessage() != null ? e.getMessage() : "play_integrity")));
            } catch (Exception e) {
                UnityPlayer.UnitySendMessage(gameObject, method, "error:" + (e.getMessage() != null ? e.getMessage() : "play_integrity"));
            }
        });
    }
}
