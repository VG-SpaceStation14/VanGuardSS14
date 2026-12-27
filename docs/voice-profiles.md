# VanGuard voice profiles — storage and runtime

## Single source of truth

VanGuardSS14 owns every persistent fact about a user's voice:

* `voice_profile` table in the main SS14 database:
  * `voice_id` (primary key, `vp_...` for saved voices and `vd_...` for drafts)
  * `owner` (SS14 account UUID)
  * `name`, `base_speaker`, `sex`
  * `pitch_semitones`, `tempo`, `warmth_db`, `brightness_db`, `resonance_db`
  * `is_draft`, `created_at`, `expires_at`
* account-level `ttsvoice_data` JSON on the preference row:
  * slot → `voice_id` placement
  * draft pointer
  * randomization cooldown timestamp
* selected `voice_id` in the character profile (`ttsprofile` column).

Slots, ownership, sponsor tier, the 0/2/5/10 slot mapping, draft TTL (24 hours),
the eight-draft cap, rename/delete/replace permissions and the randomization
cooldown are all checked in server code. The client only sends intent.

## TTS is stateless

VanGuard.TTS has no voice profile table, no SQLite file and no `VOICE_DB_PATH`.
It receives an explicit recipe with each synthesis request. The recipe is loaded
from the main SS14 database by the server and included in the `/tts` request.
`voice_id` may be sent alongside it for logs/cache identity, but TTS never
resolves ids or enforces ownership.

This keeps the game database as the single source of truth, lets profile
management work without a running TTS process, and removes the extra service
database that could fail independently.

## Runtime behaviour

`VoiceProfileSystem.Initialize` performs no database or TTS call. Voice data is
loaded lazily when the editor or speech path needs it. When `tts.enabled=false`
or the TTS URL/token is not configured, the feature reports disabled and the
server does not contact TTS. The main SS14 database is still required by the
game itself; a PostgreSQL outage is a core server database failure, not a voice
profile database failure.

## Speech path

1. SS14 resolves the selected `voice_id` from `voice_profile` (public use is not
   owner-restricted).
2. SS14 validates the stored recipe.
3. SS14 sends the recipe with text and context effects to TTS.
4. Missing/deleted profiles and database lookup failures fall back to the
   character's legacy `TTSVoice` speaker; they do not mute or crash the tick.

The SS14 audio cache key includes the recipe fingerprint, the voice id, context
effects and the TTS pipeline version from `X-VG-Pipeline-Version`.

## Migrations

* SQLite: `20261227193558_StoreVoiceProfilesInMainDatabase`
* PostgreSQL: `20261227193613_StoreVoiceProfilesInMainDatabase`

They add the `voice_profile` table and its owner/expiry indexes to the existing
main database.
