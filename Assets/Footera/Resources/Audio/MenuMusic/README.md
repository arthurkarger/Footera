# Menu soundtrack

Place the six supplied tracks here (with their Unity .meta files):

- tangled_ribbons.mp3
- sound_is_touch.mp3
- burning_through_the_haze.mp3
- asphalt_kickoff.mp3
- limitless_blue.mp3
- Violet-Drift.mp3

MenuSoundtrack loads these by resource name, uses two 2D audio sources with a four-second equal-power crossfade, and shuffles each complete cycle without immediate repeats. Audio is suspended during matches and resumes on returning to the main menu. Configure the imported clips as Streaming for mobile memory efficiency.
