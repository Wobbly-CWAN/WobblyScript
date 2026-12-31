-- Podium: the end of a game. The first three stand on blocks with their points on a board behind them, the others beside
-- them, and every camera looks at the scene.
--
-- How to play: the host stands on flat ground with about 12 m free in front and behind, looks to where the camera should
-- be, and switches the mode on under pause > Mods. The points here are made up: a game of yours has its own.
--
-- Players without mods see all of it.

-- ranking[1] won. middle: a place on flat ground, facing the camera.
local function show_podium(ranking, points, middle, seconds)
  local side = middle:facing(middle.yaw + 90)          -- along the row
  local things, blocks, spots = {}, {}, {}
  -- Nothing can appear where a player stands. So everybody goes to a free place first, the first three in front of
  -- where their blocks will be.
  for place, player in ipairs(ranking) do
    if place <= 3 then
      spots[place] = side:forward((2 - place) * 3.4):facing(middle.yaw)
      player:anchor(spots[place]:forward(3))
    else                                               -- the others: left and right, each pair further back
      local pair = math.floor((place - 4) / 2)
      local way = place % 2 == 0 and -1 or 1
      spots[place] = side:forward(way * (7.3 + 1.2 * pair)):facing(middle.yaw):forward(-1.5 * pair)
      player:anchor(spots[place])
    end
    player:set_camera("fixed", middle:forward(8):offset(0, 5.2, 0), middle:offset(0, 2.5, 0))
  end
  task.wait(2)                                         -- until they are there
  for place = 1, math.min(3, #ranking) do
    local height = 2 * (4 - place) / 3                 -- 2 m, 1.33 m, 0.67 m
    spots[place] = spots[place]:offset(0, height, 0)
    blocks[place] = world.spawn("foam_half_oblong",
      spots[place]:forward(-1.4):offset(0, -1, 0):facing(side.yaw), { anchored = true })
    if blocks[place] then table.insert(things, blocks[place]) end
    local board = world.spawn("number_board_blue", spots[place]:forward(-2.9))
    if board then
      board.number = points[ranking[place].id] or 0
      table.insert(things, board)
    end
  end
  task.wait(2)                                         -- the blocks have to be there first
  for place, player in ipairs(ranking) do
    -- Without its block (a car is parked there, say) a player stays on the ground.
    if blocks[place] and blocks[place].is_valid then player:anchor(spots[place]) end
    player:banner("You came in place " .. place .. " with " .. (points[player.id] or 0) .. " points. " ..
      ranking[1].name .. " won!")
  end
  task.wait(seconds)
  for _, player in ipairs(ranking) do
    player:set_camera("player")
    player:release()
  end
  for _, thing in ipairs(things) do thing:remove() end
end

modes.register{ on_start = function()
  local ranking, points = players.all(), {}
  local middle = ranking[1] and ranking[1].position
  if not middle then return end -- the host has no body right now
  for _, player in ipairs(ranking) do points[player.id] = math.random(0, 20) end
  table.sort(ranking, function(a, b) return points[a.id] > points[b.id] end)
  show_podium(ranking, points, middle, 15)
end }
