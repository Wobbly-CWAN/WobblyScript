-- shared/rules.lua
-- Vote Kick's rules that need nothing of the game: counting, names and the banner texts.
local rules = {}

local NAME_CHARS = 16

-- Banners draw rich text.
function rules.clean(name)
  local plain = string.gsub(name or "", "[<>%c]", "")
  plain = string.gsub(plain, "^%s+", "")
  plain = string.gsub(string.sub(plain, 1, NAME_CHARS), "%s+$", "")
  if plain == "" then return "Player" end
  return plain
end

-- "Ann", "Ann and Bob", "Ann and 2 others".
function rules.names(names)
  if #names < 2 then return names[1] or "Player" end
  if #names == 2 then return names[1] .. " and " .. names[2] end
  return names[1] .. " and " .. (#names - 1) .. " others"
end

-- How many of n voting PCs have to say yes. Silence is a no, and nobody at all can't pass a vote.
function rules.needed(n, mode)
  local need = n
  if mode == "half" then
    need = math.floor(n / 2) + 1
  elseif mode == "two_thirds" then
    need = math.floor((2 * n + 2) / 3)
  end
  return math.max(1, need)
end

-- "pass", "fail", or nil while the vote is still open. It ends as soon as it can no longer go the other way.
function rules.result(yes, no, voters, need, over)
  if yes >= need then return "pass" end
  local open = voters - yes - no
  if over or yes + open < need then return "fail" end
  return nil
end

function rules.minutes(seconds)
  if seconds <= 90 then return math.ceil(seconds) .. " s" end
  return math.ceil(seconds / 60) .. " min"
end

local HOW = "Thumbs up = yes, thumbs down = no."
local TYPED = "(players with mods vote) Type cmd yes or cmd no."

function rules.start_line(names, seconds, emotes)
  return "Vote: kick " .. names .. "? " .. (emotes and HOW or TYPED) .. " " .. seconds .. " s"
end

function rules.tally_line(names, yes, no, need, seconds, emotes)
  return "Kick " .. names .. "? " .. yes .. " yes, " .. no .. " no, " .. need .. " yes needed. " ..
    (emotes and "Thumbs up or down, " or "(players with mods vote) ") .. seconds .. " s"
end

function rules.passed_line(names, count, yes, no)
  return names .. (count == 1 and " was" or " were") .. " voted out, " .. yes .. " to " .. no .. "."
end

function rules.failed_line(yes, need) return "Vote failed, " .. yes .. " of " .. need .. " needed." end

return rules
