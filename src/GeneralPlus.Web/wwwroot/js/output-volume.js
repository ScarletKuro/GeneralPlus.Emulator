// SPDX-License-Identifier: GPL-2.0-or-later
// Seconds in which most of a change is done, so that it does not click.
const FadeTime = 0.015;

// Sets the amplitude of a playing or resting audio context. A suspended context's clock stands
// still: a fade would start only when sound returns, at the old amplitude.
export function setOutputGain(context, gain, value) {
    const now = context.currentTime;
    gain.cancelScheduledValues(now);
    if (context.state === 'running') {
        gain.setTargetAtTime(value, now, FadeTime);
    } else {
        gain.setValueAtTime(value, now);
    }
}
