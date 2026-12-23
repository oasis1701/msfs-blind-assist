# iniBuilds A350 rules, the lights that speak — rules in full

Each section is the complete text of one rule. Its one-line form, under the same ID, is in `.claude/rules/inibuilds-a350-lamps.md`, which Claude Code loads when it reads the code that speaks the A350's lights. Background: [inibuilds-a350.md](../inibuilds-a350.md) ("Panels and announcements").

## A350-43

The ATC message light (`INI_ATC_MSG_LIGHT`, both sides' lights from one rule, said as "ATC message light") flashes from the moment an uplink arrives until the pilot answers the message or presses the button. Every other light that flashes is netted by `A350LampSpeech`: one "on", and one "off" once it has stayed dark 3 seconds.

On the owner's flight of 2026-12-20 this light was not netted. Its flash reaches the app through a once-a-second read as lit 1 to 3 s and dark 2.0 to 3.5 s (234 flips in that flight's speech log; 98 of the 107 dark phases were 3 s), so a dark phase stood right on the 3 second wait: about every second flash was said as "ATC message light off", then two seconds later "ATC message light on". 122 such sentences were spoken for ten messages, the pair every 5 to 6 seconds for the most part, at times 10 to 30 seconds apart.

The light itself flashes faster than that. On 1.2.8 a faster sampler measured it lit 0.56 s and dark 0.6 s (2026-11-02 at VCBI, `A350UplinkCalloutTests`). A flash of about 1.16 s read once a second shows as the slow beat of the two periods, which fits the 2 to 3.5 s phases of the log; that reading is the controller's, the 2.0.0 flash was not measured with a fast sampler. It means the dark phases as the app sees them depend on how often the light is read: read every 1.05 s the same flash would show dark phases near 6 s. Change the read rate of the lights and measure this light's phases again.

The controller took the spoken pairs for a defect and offered to make them one "on" and one "off". The owner's answer (2026-12-21): "Actually, that light announcement is a good way of knowing that an unanswered ATC message is currently showing in the mailbox, so I actually find this quite helpful. Maybe the interval at which it is spoken could be lengthened slightly, but the repeated announcement is actually desirable in this case." Asked for the interval, with the offer of one sentence every 15 seconds and no "off" between the flashes: "Every 15 seconds".

- **A reminder, not a light change** (`A350LampReminder`): "ATC message light on" at the first batch end after the light comes on (no gather period), the same sentence again at the first batch end that finds it lit once `RepeatMs` (15 000 ms) have passed since it was last said, and "ATC message light off" once it has stayed dark `OffHoldMs` (6 000 ms). A light that stays lit without flashing is repeated the same way.
- **Nothing between the flashes.** The light is not off while it flashes, so "off" is never said for a dark phase. 6 seconds is nearly twice the longest dark phase measured and leaves room for one late read.
- **A repeat due in a dark phase waits for the light to be read lit again.** A flash cannot be told from an answer for a few seconds, and "on" must not be said after the pilot put the light out.
- **The pilot's own press says no "off"**: the light put out within `PressedLampMs` of a press of either ATC MSG row is the press's own, as for every light. A press only ever puts the light out, so the light lit again after it is the next message, or this one still waiting, and is said at once, not at the first one's next repeat (as a master light lit again after its press is the next warning; review of PR 392: a second uplink 3 s after an answer waited about 11 s more, as the light counted as on until 6 s dark). A turn while the announcer is suppressed (a flight just loaded) is not said either; a light found lit that way is still a waiting message and is said one interval later.
- **Its turns never go to `A350LampSpeech`** (`HandleLampDelivery` hands them to the reminder and goes on): both would speak. The annunciator test, which lights every light, makes the reminder forget the light.
- **Its Ctrl+M row "ATC message light" mutes it**, asked as each sentence falls due, so unticking it during a message stops the next sentence and ticking it brings the next one back.

Never net this light down to one sentence again, and never shorten or lengthen the interval without the owner's word.

Not proven in the aircraft: the reminder is built from the speech log's timings and tested on them; it has not been heard on an uplink yet.

Pinned by `A350LampReminderTests` (every test), `A350UplinkCalloutTests` (the 1.2.8 flash at its measured rate: eight "on" in 110 seconds, then "off"; until 2026-12-21 these tests pinned one "on" and one "off") and `A350LampAnnouncementTests` (`The_atc_message_light_reminds_every_15_seconds_while_it_flashes`, `The_atc_message_reminder_is_muted_by_the_lights_own_row`, `The_atc_message_light_put_out_by_its_own_button_says_no_off`, `A_message_arriving_right_after_the_pilots_press_is_said_at_once`, `The_annunciator_test_is_no_atc_message`).
