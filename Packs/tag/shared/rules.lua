-- shared/rules.lua
-- Tag's rules that need no game: the gates call these directly.
local rules = {}

-- How many are "it" with n players.
function rules.it_count(n)
  if n >= 13 then return 3 end
  if n >= 7 then return 2 end
  return 1
end

-- Whether a and b ({x, y, z}: centres) are close enough to tag. A seated runner's body sits inside the vehicle.
function rules.touches(a, b, seated)
  local dx, dz = a.x - b.x, a.z - b.z
  local reach = seated and 3.0 or 1.6
  return dx * dx + dz * dz <= reach * reach and math.abs(a.y - b.y) <= 1.8
end

-- "Ann", "Ann and Bob", "Ann, Bob and Cy"
function rules.names(list)
  if #list < 2 then return list[1] or "" end
  return table.concat(list, ", ", 1, #list - 1) .. " and " .. list[#list]
end

-- Banners draw rich text, on one line.
function rules.clean(name)
  local plain = string.gsub(name, "[<>%c]", "")
  if not string.find(plain, "%S") then return "Player" end
  return string.sub(plain, 1, 16)
end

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
  if #tied > 1 then return "It's a tie! " .. rules.names(tied) .. " with " .. points(best) end
  local line = best.name .. " wins with " .. points(best) .. "!"
  if #ranking > 1 then line = line .. " " .. rows(ranking, 2, 3) end
  return line
end

-- What "Tag is over" lists.
function rules.standings(ranking) return rows(ranking, 1, 3) end

return rules
