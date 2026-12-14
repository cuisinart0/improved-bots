# Bot Speech Pacing (`bot-speech-pacing`)

Harmony patch on `Character.Speak` (`SharedProject/SharedSource/Commands/BotSpeechPacingPatch.cs`) that keeps AI bot chat readable during ImprovedBots missions by spacing consecutive lines from the same bot at least **2.2 seconds** apart (bumping `AIChatMessage.SendDelay` up to a **8.0 second** cap) instead of firing back-to-back in a burst.

During **Mine Resources** or **Loot Corpses** gear-up prep, the prefix also suppresses routine vanilla `"getdivinggear"` and `"getoxygentank"` chatter while leaving genuine missing-gear warnings intact. Tracked per-bot timestamps (`LastScheduledSpeakTime`) are cleared on round end and plugin unload.
