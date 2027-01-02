# Kinds you can spawn

The kinds `world.spawn` takes. `world.kinds()` lists those your game version has, and the host can type `ws spawnables` in the
console for the same list. The names in the Label column are the game's own asset names, the same in every language.

## Good to know

- The five potions (`potion_speed` and the rest) and the two wands (`blue_wand`, `green_wand`) act on players.
- `taxi` lets its driver start the game's taxi job from the seat.
- The `number_board_...` kinds show a number: set the spawned board's `number` to a whole number.
- `garbage_truck` may be picked up by a running garbage job.
- `ice_cream_truck` sells ice creams: a player who buys one pays for it.
- Vehicles can't be anchored.
- `hard_hat_fence` and `building_fence_with_sign` are 6.4 m wide, 4.3 m high and 0.34 m thick, and their position is the bottom middle. They are thin, so do not count on them to stop a fast car. Vanilla players (vanilla, the game without mods) see them too. Not tried in a game.
- `game_2` is a small cassette, 0.385 x 0.068 x 0.437 m, and its position is the middle of its underside.
- `rocket_bike` is missing from the older game version 0.9.6.5, where `world.spawn` answers `not in this game version`.
- What a spawned thing makes by itself isn't your pack's: spells from `spell_book` and ice creams from `ice_cream_truck` aren't counted and aren't removed with it.
- Money, things that unlock something or write to a player's save, and things a mission or a job asks for are left out.

## Air vehicles

| Kind | Prop, vehicle or board | Group | Label |
|---|---|---|---|
| `fighter_jet` | vehicle | air vehicles | Fighter jet |
| `fighter_plane` | vehicle | air vehicles | Fighter Plane |
| `glider` | vehicle | air vehicles | Glider |
| `helicopter` | vehicle | air vehicles | Helicopter |
| `helicopter_big` | vehicle | air vehicles | Helicopter Big |
| `helicopter_police` | vehicle | air vehicles | Helicopter Police |
| `hot_air_balloon_1` | vehicle | air vehicles | HotAir Baloon1 |
| `hot_air_balloon_2` | vehicle | air vehicles | HotAir Baloon2 |
| `large_plane` | vehicle | air vehicles | Large Plane |
| `rescue_helicopter` | vehicle | air vehicles | Rescue Helicopter |
| `sea_plane` | vehicle | air vehicles | Sea Plane |
| `ufo` | vehicle | air vehicles | UFO |
| `weather_drone` | vehicle | air vehicles | WeatherDrone |
| `wobbly_plane` | vehicle | air vehicles | WobblyPlane |
| `yellow_plane` | vehicle | air vehicles | Yellow Plane |

## Board games

| Kind | Prop, vehicle or board | Group | Label |
|---|---|---|---|
| `blue_piece` | prop | board games | Blue Piece |
| `checker_red` | prop | board games | Checker Red |
| `checker_white` | prop | board games | Checker White |
| `chess_bishop_black` | prop | board games | Chess Bishop Black |
| `chess_bishop_white` | prop | board games | Chess Bishop White |
| `chess_king_black` | prop | board games | Chess King Black |
| `chess_king_white` | prop | board games | Chess King White |
| `chess_knight_black` | prop | board games | Chess Knight Black |
| `chess_knight_white` | prop | board games | Chess Knight White |
| `chess_pawn_black` | prop | board games | Chess Pawn Black |
| `chess_pawn_white` | prop | board games | Chess Pawn White |
| `chess_queen_black` | prop | board games | Chess Queen Black |
| `chess_queen_white` | prop | board games | Chess Queen White |
| `chess_rook_black` | prop | board games | Chess Rook Black |
| `chess_rook_white` | prop | board games | Chess Rook White |
| `dice` | prop | board games | Dice |
| `green_piece` | prop | board games | Green Piece |
| `red_piece` | prop | board games | Red Piece |
| `yellow_piece` | prop | board games | Yellow Piece |

## Building blocks

| Kind | Prop, vehicle or board | Group | Label |
|---|---|---|---|
| `foam_block_bridge` | prop | building blocks | Foam Block Bridge |
| `foam_cube` | prop | building blocks | Foam Cube |
| `foam_cylinder` | prop | building blocks | Foam Cylinder |
| `foam_cylinder_small` | prop | building blocks | Foam Cylinder Small |
| `foam_flat` | prop | building blocks | Foam Flat |
| `foam_half_cylinder` | prop | building blocks | Foam half Cylinder |
| `foam_half_oblong` | prop | building blocks | Foam half Oblong |
| `foam_half_wedge` | prop | building blocks | Foam half Wedge |
| `foam_half_wedge_tall` | prop | building blocks | Foam half WedgeTall |

## Construction

| Kind | Prop, vehicle or board | Group | Label |
|---|---|---|---|
| `brick_stack` | prop | construction | Brick Stack |
| `building_fence_with_sign` | prop | construction | Building Fence with Sign |
| `claw_hammer` | prop | construction | Claw Hammer |
| `hard_hat_fence` | prop | construction | Hard Hat Fence |
| `lump_hammer` | prop | construction | Lump Hammer |
| `wood_stack` | prop | construction | Wood Stack |

## Food

| Kind | Prop, vehicle or board | Group | Label |
|---|---|---|---|
| `apple` | prop | food | Apple |
| `baguette` | prop | food | Baguette |
| `banana` | prop | food | Banana |
| `bean` | prop | food | Bean |
| `burger` | prop | food | Burger |
| `burrito` | prop | food | Barrito |
| `cake_slice` | prop | food | Cake slice |
| `carrot` | prop | food | Carrot |
| `cauliflower` | prop | food | Cauliflower |
| `cauliflower_2` | prop | food | Cauiflower |
| `cereal` | prop | food | Cereal |
| `cheese` | prop | food | Cheese |
| `chicken` | prop | food | Chicken |
| `chocolate` | prop | food | Chocolate |
| `chocolate_icecream` | prop | food | Chocolate icecream |
| `corn` | prop | food | Corn |
| `crisps` | prop | food | Crisps |
| `croissant` | prop | food | Croissant |
| `donut` | prop | food | Donut |
| `eclair` | prop | food | Eclair |
| `ham` | prop | food | Ham |
| `hotdog` | prop | food | Hotdog |
| `ice_slice` | prop | food | IceSlice |
| `icecream_cone` | prop | food | Icecream Cone |
| `icecream_scoop_cone` | prop | food | Icecream Scoop Cone |
| `icelolly` | prop | food | Icelolly |
| `lettuce` | prop | food | Lettuce |
| `milk` | prop | food | Milk |
| `pizza` | prop | food | Pizza |
| `popcorn` | prop | food | Popcorn |
| `soda` | prop | food | Soda |
| `steak` | prop | food | Steak |
| `tomatoes` | prop | food | Tomatos |
| `two_sided_lolly` | prop | food | Two Sided lolly |
| `veggie_sausage` | prop | food | Veggie Sausage |
| `water_melon` | prop | food | WaterMelon |

## Jungle

| Kind | Prop, vehicle or board | Group | Label |
|---|---|---|---|
| `banana_to_peel` | prop | jungle | Banana To Peel |
| `breakable_crate` | prop | jungle | Breakable crate |
| `stone_o` | prop | jungle | Stone O |
| `stone_x` | prop | jungle | Stone X |

## Land vehicles

| Kind | Prop, vehicle or board | Group | Label |
|---|---|---|---|
| `ambulance` | vehicle | land vehicles | Ambulance |
| `bus` | vehicle | land vehicles | Bus |
| `camper_van` | vehicle | land vehicles | CamperVan |
| `caveman_car` | vehicle | land vehicles | CavemanCar |
| `clown_car` | vehicle | land vehicles | ClownCar |
| `combine_harvester` | vehicle | land vehicles | Combine Harvester |
| `convertible` | vehicle | land vehicles | Convertable |
| `delivery_truck` | vehicle | land vehicles | Delivery Truck |
| `destroyed_car` | vehicle | land vehicles | Destroyed Car |
| `dump_truck` | vehicle | land vehicles | DumpTruck |
| `estate` | vehicle | land vehicles | Estate |
| `fbi` | vehicle | land vehicles | FBI |
| `fire_truck` | vehicle | land vehicles | FireTruck |
| `flat_bed` | vehicle | land vehicles | FlatBed |
| `flat_bed_2` | vehicle | land vehicles | FlatBed 2 |
| `flying_car` | vehicle | land vehicles | Flying Car |
| `forklift` | vehicle | land vehicles | Forklift |
| `formula_wobbly` | vehicle | land vehicles | FormularWobbly |
| `garbage_truck` | vehicle | land vehicles | Garbage Truck |
| `go_kart` | vehicle | land vehicles | Go Kart |
| `golf_cart` | vehicle | land vehicles | GolfCart |
| `hamster_ball` | vehicle | land vehicles | Hamster Ball |
| `hatch_back` | vehicle | land vehicles | HatchBack |
| `hover_board` | vehicle | land vehicles | HoverBoard |
| `hover_craft` | vehicle | land vehicles | HoverCraft |
| `ice_cream_truck` | vehicle | land vehicles | IceCreamTruck |
| `jeep` | vehicle | land vehicles | Jeep |
| `jelly_car` | vehicle | land vehicles | JellyCar |
| `lab_race_car` | vehicle | land vehicles | Lab Race Car |
| `lab_water_bottle` | vehicle | land vehicles | Lab Water Bottle |
| `limo` | vehicle | land vehicles | Limo |
| `monster_truck` | vehicle | land vehicles | MonsterTruck |
| `motor_chopper` | vehicle | land vehicles | MotorChopper |
| `muscle_car` | vehicle | land vehicles | Muscle Car |
| `old_car` | vehicle | land vehicles | Old Car |
| `pickup` | vehicle | land vehicles | Pickup |
| `pizza_delivery` | vehicle | land vehicles | Pizza Delivery |
| `police_car` | vehicle | land vehicles | Police Car |
| `police_super_car` | vehicle | land vehicles | PoliceSuperCar |
| `quad_bike` | vehicle | land vehicles | QuadBike |
| `road_roller` | vehicle | land vehicles | Road Roller |
| `rocket_bike` | vehicle | land vehicles | Rocket Bike |
| `saloon` | vehicle | land vehicles | Saloon |
| `scooter` | vehicle | land vehicles | Scooter |
| `sewer_bike` | vehicle | land vehicles | SewerBike |
| `space_hopper` | vehicle | land vehicles | Space Hopper |
| `sports_car` | vehicle | land vehicles | Sports Car |
| `talking_sofa` | vehicle | land vehicles | TalkingSofa |
| `taxi` | vehicle | land vehicles | Taxi |
| `temple_segway` | vehicle | land vehicles | TempleSegway |
| `three_wheeler` | vehicle | land vehicles | Three Wheeler |
| `toxic_waste_truck` | vehicle | land vehicles | Toxic Waste truck |
| `toy_car` | vehicle | land vehicles | Toy Car |
| `tractor` | vehicle | land vehicles | Tractor |
| `tree_cutter` | vehicle | land vehicles | Tree Cutter |
| `water_tank` | vehicle | land vehicles | Water Tank |
| `wrecking_ball` | vehicle | land vehicles | Wrecking Ball |

## Number boards

| Kind | Prop, vehicle or board | Group | Label |
|---|---|---|---|
| `number_board_blue` | board | number boards | Number board blue |
| `number_board_green` | board | number boards | Number board green |
| `number_board_red` | board | number boards | Number board red |
| `number_board_yellow` | board | number boards | Number board yellow |

## Sea vehicles

| Kind | Prop, vehicle or board | Group | Label |
|---|---|---|---|
| `bumper_boat_1` | vehicle | sea vehicles | BumberBoat1 |
| `bumper_boat_2` | vehicle | sea vehicles | BumberBoat2 |
| `bumper_boat_3` | vehicle | sea vehicles | BumberBoat3 |
| `jet_ski` | vehicle | sea vehicles | JetSki |
| `motor_boat` | vehicle | sea vehicles | MotorBoat |
| `speed_boat` | vehicle | sea vehicles | Speed Boat |
| `transport_boat` | vehicle | sea vehicles | Transport Boat |
| `tug_boat` | vehicle | sea vehicles | TugBoat |
| `yacht` | vehicle | sea vehicles | Yacht |

## Sports

| Kind | Prop, vehicle or board | Group | Label |
|---|---|---|---|
| `beach_ball` | prop | sports | BeachBall |
| `beach_ball_large` | prop | sports | BeachBall Large |
| `bowling_aid` | prop | sports | Bowling Aid |
| `bowling_ball` | prop | sports | Bowling Ball |
| `bowling_pin` | prop | sports | Bowling Pin |
| `football_large` | prop | sports | Football Large |
| `golf_bag` | prop | sports | Golf Bag |
| `golf_ball_green` | prop | sports | Golf Ball Green |
| `golf_ball_orange` | prop | sports | Golf Ball Orange |
| `golf_ball_white` | prop | sports | Golf Ball White |
| `golf_ball_yellow` | prop | sports | Golf Ball Yellow |
| `golf_club` | prop | sports | Golf Club |
| `golf_club_driver` | prop | sports | Golf Club Driver |
| `golf_club_iron` | prop | sports | Golf Club Iron |
| `trampoline` | prop | sports | trampoline |

## Tools

| Kind | Prop, vehicle or board | Group | Label |
|---|---|---|---|
| `gong_hammer` | prop | tools | Gong Hammer |
| `ice_chisel` | prop | tools | IceChisel |
| `ice_pick` | prop | tools | IcePick |
| `jackhammer` | prop | tools | Jackhammer |
| `pick_axe` | prop | tools | PickAxe |

## Toys

| Kind | Prop, vehicle or board | Group | Label |
|---|---|---|---|
| `balloon_dog` | prop | toys | Baloon Dog |
| `balloon_giraffe` | prop | toys | Baloon Giraffe |
| `balloon_snake` | prop | toys | Baloon Snake |
| `balloon_sword` | prop | toys | Baloon Sword |
| `bouncy_castle` | prop | toys | Bouncy Castle |
| `game_2` | prop | toys | Game 2 |
| `horse_on_stick` | prop | toys | Horse on Stick |
| `rocking_horse` | prop | toys | Rocking Horse |
| `toy_helicopter` | prop | toys | Toy Helicopter |

## Tv studio

| Kind | Prop, vehicle or board | Group | Label |
|---|---|---|---|
| `anchor` | prop | tv studio | Anchor |
| `cactus` | prop | tv studio | Cactus |
| `cactus_2` | prop | tv studio | Cactus2 |
| `campfire` | prop | tv studio | Campfire |
| `clap_board` | prop | tv studio | Clap Board |
| `cow_skull` | prop | tv studio | CowSkull |
| `crab` | prop | tv studio | Crab Prop |
| `flag` | prop | tv studio | Flag Prop |
| `message_bottle` | prop | tv studio | MessageBottle |
| `moon_buggy` | prop | tv studio | Moon Buggy |
| `moon_rock` | prop | tv studio | Moon Rock |
| `moon_rock_2` | prop | tv studio | Moon Rock2 |
| `moon_rover` | prop | tv studio | Moon Rover Prop |
| `robot` | prop | tv studio | Robot Prop |
| `rocket_cutout` | prop | tv studio | Rocket Cutout |
| `science_box` | prop | tv studio | Science box |
| `shipwreck` | prop | tv studio | Shipreck Prop |
| `treasure_chest` | prop | tv studio | treasure Chest Prop |
| `tumble_weed` | prop | tv studio | Tumble Weed prop |
| `wagon` | prop | tv studio | Wagon Prop |

## Wizard

| Kind | Prop, vehicle or board | Group | Label |
|---|---|---|---|
| `blue_wand` | prop | wizard | Blue Wand |
| `green_wand` | prop | wizard | Green Wand |
| `potion_big_nose` | prop | wizard | Potion BigNose |
| `potion_fart` | prop | wizard | Potion Fart |
| `potion_jump` | prop | wizard | Potion Jump |
| `potion_long_arms` | prop | wizard | Potion LongArms |
| `potion_speed` | prop | wizard | Potion Speed |
| `spell_book` | prop | wizard | SpellBook |
