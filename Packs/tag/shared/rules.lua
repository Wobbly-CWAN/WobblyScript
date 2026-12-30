-- shared/rules.lua
-- Tag's rules that need no game: the gates call these directly.
local rules = {}

-- How many are "it" with n players.
function rules.it_count(n)
  if n >= 13 then return 3 end
  if n >= 7 then return 2 end
  return 1
end

-- Whether a and b ({x, y, z}: centres) are close enough to tag. Two players pushed together come to rest 0.26 to 1.34 m
-- apart, mostly under 0.7 m, and everyone's screen shows both equally late, so a longer reach would only show as tags
-- from thin air. A seated runner's body sits inside the vehicle: 1.6 m from its own side of a delivery truck, about
-- 2.3 m from the middle of one.
function rules.touches(a, b, seated)
  local dx, dz = a.x - b.x, a.z - b.z
  local reach = seated and 3.0 or 1.2
  return dx * dx + dz * dz <= reach * reach and math.abs(a.y - b.y) <= 1.8
end

-- "Ann", "Ann and Bob", "Ann, Bob and Cy"
function rules.names(list)
  if #list < 2 then return list[1] or "" end
  return table.concat(list, ", ", 1, #list - 1) .. " and " .. list[#list]
end

-- The game's banner has room for 4 lines and cuts off the first and last of more. NAME_ROOM is the widest name that still
-- leaves room for " and" in bold, or for a score, on its line. Widths are the banner font's own, rounded up.
local NAME_ROOM = 458
local NUMBER_ROOM = 128           -- " (16)"
local UNKNOWN = 36                -- other alphabets: the game takes them from another font
local WIDTHS = {}
for _, row in ipairs({
  { 12, "',:ijl" },
  { 15, "!.;" },
  { 22, " \"()*I[]fst" },
  { 25, "-/1?J\\cehkruv|" },
  { 27, "48Ladnoxyz" },
  { 31, "$69=AEFSTUY_bgpq" },
  { 34, "&02357GHKPRV^`w{}" },
  { 37, "#BCDOQXZ" },
  { 41, "%+Nm~" },
  { 43, "MW" },
  { 48, "@" },
}) do
  for i = 1, #row[2] do WIDTHS[string.sub(row[2], i, i)] = row[1] end
end

-- At most 16 characters, and fewer when they're wide.
local function cut(name, room)
  for i = 1, #name do
    room = room - (WIDTHS[string.sub(name, i, i)] or UNKNOWN)
    if room < 0 or i > 16 then return (string.gsub(string.sub(name, 1, i - 1), "%s+$", "")) end
  end
  return name
end

-- Banners draw rich text.
function rules.clean(name)
  local plain = string.gsub(name, "[<>%c]", "")
  plain = string.gsub(plain, "^%s+", "")
  if plain == "" then return "Player" end
  return cut(plain, NAME_ROOM)
end

-- "Name (2)" for the second player with one name.
function rules.numbered(name, n)
  if n < 2 then return name end
  return cut(name, NAME_ROOM - NUMBER_ROOM) .. " (" .. n .. ")"
end

-- names: a list, each already bold or not.
function rules.it_line(names) return rules.names(names) .. (#names == 1 and " is it!" or " are it!") end

function rules.minute_line(names) return "1 minute left! Still it: " .. rules.names(names) end

-- scores: a list of {id = number, name =, score =}. Returns a sorted copy, the best first.
function rules.ranking(scores)
  local list = {}
  for i, s in ipairs(scores) do list[i] = s end
  table.sort(list, function(a, b)
    if a.score ~= b.score then return a.score > b.score end
    return a.id < b.id
  end)
  return list
end

local function points(s) return tostring(math.floor(s.score)) end

local function rows(ranking, from, to)
  local out = {}
  for i = from, math.min(to, #ranking) do out[#out + 1] = ranking[i].name .. " " .. points(ranking[i]) end
  return table.concat(out, ", ")
end

-- The line at the end of a round. Within 1 point of the best is a tie.
function rules.score_line(ranking)
  local best = ranking[1]
  if not best then return nil end
  local tied = {}
  for _, s in ipairs(ranking) do
    if best.score - s.score <= 1 and #tied < 3 then tied[#tied + 1] = s.name end
  end
  if #tied > 1 then return "Tie with " .. points(best) .. "! " .. rules.names(tied) end
  local line = best.name .. " wins with " .. points(best) .. "!"
  if #ranking > 1 then line = line .. " " .. rows(ranking, 2, 3) end
  return line
end

-- What "Tag is over" lists.
function rules.standings(ranking) return rows(ranking, 1, 3) end

return rules
