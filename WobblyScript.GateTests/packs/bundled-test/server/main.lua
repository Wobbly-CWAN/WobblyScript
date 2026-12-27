-- TA6: a pack that travels inside the DLL, with a shared file and a setting.
local words = require("shared/words")
log.info(words.hello, "loud", tostring(settings.get("loud")))
