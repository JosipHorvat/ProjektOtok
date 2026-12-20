# Otok player audio

The detective's close-up effects play locally through the SFX group in AudioMixer. ElevenLabs is used during production only. No account or network connection is needed in the game.

## Knockdown

The Player object in Sandbox has PlayerKnockdownSFX. Tune the three volume sliders there. Replace clips in its arrays to audition new takes. Each event excludes the previous take in its own group.

| Cue | Trigger | Starting volume |
|---|---|---|
| Hit | KnockdownStarted, at launch | 0.82 |
| Fall | KnockdownLanded, once when the chest or pelvis hits a supporting surface | 0.86 |
| Rise | RiseStarted, when the get-up starts | 0.54 |

Keep the pause between the fall and the rise quiet. The delay depends on physics. Do not combine these cues into one timed sound or add a second landing event to the clip.

## Production record

ElevenLabs flow Otok — Detective Foley (OeNijfhX5KzqjlZaTyRF), model eleven_text_to_sound_v2. Sources were trimmed and faded, then exported as 44.1 kHz mono 16-bit PCM in Assets/Audio/PlayerSounds/Knockdown.

| File | Generation ID | Source start (ms) | Duration (ms) |
|---|---|---:|---:|
| Fall_A.wav | 9s5Cb6ckS3df0h8Emc1e | 860 | 530 |
| Fall_B.wav | TMkJqDaNDJvrYhaQxo0H | 560 | 470 |
| Fall_C.wav | jADddQ4Aom27x5hPLlgm | 1320 | 460 |
| Hit_A.wav | r39p9q8iccLOWAURMmss | 0 | 330 |
| Hit_B.wav | EMlmgC1Q60W0Zfn8HtPi | 230 | 390 |
| Hit_C.wav | fg8Z756K9PVYTDXrZd0A | 160 | 360 |
| Rise_A.wav | xsVBpoKZsGj6i5x8CvkH | 10 | 590 |
| Rise_B.wav | VbWZgkhHUpL9DzK0dx8n | 40 | 540 |
| Rise_C.wav | 3SV5cdOUGQd3a1CCFceg | 1390 | 510 |

## Next sounds

Keep existing surface footsteps on PlayerFootstepSFX. For jumps, vary landing level by impact speed and suppress it during ragdoll recovery. For knife attacks, separate the blade passing through air from the contact sound so misses remain audible. Keep exertion breaths sparse and separate from cloth sounds so one voice can be used consistently for the detective.
