# Builtins a pack can reach

Every builtin of the nine MoonSharp core modules (plus the global constants) at the pinned commit. "cap" means a
wrapper in `Wrappers.cs` checks the input first, "bounded" that its work is linear in an input that is itself capped
(or in the number of arguments or table entries a call budget already bounds), "constant" that it does a fixed amount
of work. The `..` operator runs in the VM and is covered by the allocation meter on every instruction.

## Basic
| Builtin | |
|---|---|
| `assert`, `error`, `type` | constant |
| `select`, `tonumber` | bounded |
| `tostring` | bounded (its `__tostring` runs Lua under the guard) |
| `collectgarbage`, `print` | removed |

## Global constants
`_G`, `_VERSION`: constant. `_MOONSHARP`: removed.

## TableIterators
`ipairs`, `pairs`, `next`: constant per step.

## Metatables
`setmetatable`, `getmetatable`, `rawget`, `rawset`, `rawequal`, `rawlen`: constant.

## String
| Builtin | |
|---|---|
| `rep`, `format`, `byte`, `unicode`, `char`, `find`, `match`, `gmatch`, `gsub` | cap |
| `len`, `lower`, `upper`, `reverse`, `sub`, `startsWith`, `endsWith`, `contains` | bounded |
| `dump` | removed |

## Table
| Builtin | |
|---|---|
| `concat`, `insert`, `remove`, `sort` (our own merge sort), `unpack` (also global) | cap |
| `pack` (also global) | bounded |

## ErrorHandling
`pcall`, `xpcall`: constant; the called function runs under the guard. A guard abort passes through both.

## Math
All functions and constants: constant.

## Bit32
All functions: constant.

## Coroutine
| Builtin | |
|---|---|
| `create`, `wrap` | cap (16 live) |
| `resume`, `status`, `running`, `yield` | constant; resumed Lua runs under the guard |

## Removed besides the above
`load`, `loadsafe`, `loadfile`, `loadfilesafe`, `dofile`, `require`, `package`, `getfenv`, `setfenv`. The IO, OS,
Debug, Dynamic and Json modules are never registered.
