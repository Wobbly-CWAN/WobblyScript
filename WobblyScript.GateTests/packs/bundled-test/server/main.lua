-- TA6: a pack that travels inside the DLL, with a shared file and a setting.
local words = require("shared/words")
print(words.hello, "loud", tostring(settings.loud))
