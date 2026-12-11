#import <UIKit/UIKit.h>

// Zero-allocation UIImpactFeedbackGenerator cache for Ski View Wave 1 haptics.
// Styles: 0 = Light, 1 = Medium, 2 = Heavy, 3 = Rigid (iOS 13+), 4 = Soft (iOS 13+).
static UIImpactFeedbackGenerator* GetGenerator(int style)
{
    static UIImpactFeedbackGenerator* gens[5] = { nil, nil, nil, nil, nil };
    if (style < 0 || style > 4) style = 1;
    if (gens[style] == nil)
    {
        UIImpactFeedbackStyle s = UIImpactFeedbackStyleMedium;
        if (style == 0) s = UIImpactFeedbackStyleLight;
        else if (style == 2) s = UIImpactFeedbackStyleHeavy;
        else if (style == 3)
        {
            if (@available(iOS 13.0, *)) s = UIImpactFeedbackStyleRigid;
            else s = UIImpactFeedbackStyleHeavy;
        }
        else if (style == 4)
        {
            if (@available(iOS 13.0, *)) s = UIImpactFeedbackStyleSoft;
            else s = UIImpactFeedbackStyleLight;
        }
        gens[style] = [[UIImpactFeedbackGenerator alloc] initWithStyle:s];
    }
    return gens[style];
}

static void FireImpact(int style, float intensity)
{
    UIImpactFeedbackGenerator* g = GetGenerator(style);
    if (g == nil) return;
    if (intensity < 0.05f) intensity = 0.05f;
    if (intensity > 1.0f) intensity = 1.0f;
    if (@available(iOS 13.0, *)) [g impactOccurredWithIntensity:intensity];
    else [g impactOccurred];
}

extern "C" void SkiHaptics_Impact(int style, float intensity)
{
    if ([NSThread isMainThread]) FireImpact(style, intensity);
    else dispatch_async(dispatch_get_main_queue(), ^{ FireImpact(style, intensity); });
}

extern "C" void SkiHaptics_DoubleImpact(int style, float intensity1, int delayMs, float intensity2)
{
    int clampedDelay = delayMs < 20 ? 20 : (delayMs > 400 ? 400 : delayMs);
    dispatch_block_t run = ^{
        FireImpact(style, intensity1);
        dispatch_after(dispatch_time(DISPATCH_TIME_NOW, (int64_t)clampedDelay * NSEC_PER_MSEC),
                       dispatch_get_main_queue(), ^{
            FireImpact(style, intensity2);
        });
    };
    if ([NSThread isMainThread]) run();
    else dispatch_async(dispatch_get_main_queue(), run);
}
