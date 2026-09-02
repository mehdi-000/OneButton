#import <AVFoundation/AVFoundation.h>

// Unity puts iOS apps in the Ambient audio session category, which the hardware
// ring/silent switch mutes — fine for an app, wrong for a game: flicking the
// switch to silent kills the whole soundtrack with no in-game explanation.
// Playback keeps sound on regardless of the switch.
//
// MixWithOthers is deliberate: the project ships with muteOtherAudioSources
// off, so the game has never interrupted the player's own music, and plain
// Playback would start doing exactly that.
//
// Called from C# rather than a load-time constructor because Unity configures
// the session during its own audio init and would overwrite an earlier call.
extern "C" void CPD_SetAudioSessionPlayback(void)
{
    AVAudioSession *session = [AVAudioSession sharedInstance];
    NSError *error = nil;

    if (![session setCategory:AVAudioSessionCategoryPlayback
                  withOptions:AVAudioSessionCategoryOptionMixWithOthers
                        error:&error])
    {
        NSLog(@"[CrazyPanDog] audio session setCategory failed: %@", error);
        return;
    }

    error = nil;
    if (![session setActive:YES error:&error])
        NSLog(@"[CrazyPanDog] audio session setActive failed: %@", error);
}
