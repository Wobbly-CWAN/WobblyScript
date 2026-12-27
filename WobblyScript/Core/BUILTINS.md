# Builtins a pack can reach

Every builtin of the nine MoonSharp core modules (plus the global constants) at the pinned commit. "cap" means a
wrapper in `Wrappers.cs` checks the input first, "bounded" that its work is linear in an input that is itself capped
(or in the number of arguments or table entries a call budget already bounds), "constant" that it does a fixed amount
of work. The `..` operator runs in the VM and is covered by the allocation meter on every instruction.

**Every CLR function a pack can reach charges the guard once per call.** CLR calling CLR (`pcall`, `__pairs`,
`__tostring`, a sort comparator) runs no Lua instruction, so without the charge the guard would never look at the stack,
budget, memory or deadline. `Sandbox.NewScript` wraps everything reachable from `_G`; module functions, the sort's
comparator calls, gsub's replacement calls, the `gmatch` iterator and the `coroutine.wrap` callbacks charge themselves.
A handle to a module's object has its own `__tostring` and `__eq`, which charge and run no Lua.
The player handle's `valid`, `position` and `has_perm` charge too: each runs the game's or another mod's code.
Not charged: the player handle's `__tostring` and `__eq` and the iterators that `pairs` and `ipairs` return, which call
nothing.

## Basic
| Builtin | |
|---|---|
| `assert`, `error`, `type` | constant |
| `select`, `tonumber` | bounded |
| `tostring` | bounded (its `__tostring` is charged or runs Lua under the guard) |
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
| `rep`, `format`, `byte`, `unicode`, `char` | cap |
| `find`, `match`, `gmatch`, `gsub` | cap; work cap: #subject × (#pattern + 400) ≤ 8,000,000, and a `%b` subject ≤ 4,096; a plain find is exempt |
| `len`, `lower`, `upper`, `reverse`, `sub`, `startsWith`, `endsWith`, `contains` | bounded |
| `dump` | removed |

The matcher can't be stopped mid-call, hence the work cap: long subjects need short patterns.

## Table
| Builtin | |
|---|---|
| `concat`, `insert`, `remove`, `sort` (our own merge sort), `unpack` (also global) | cap |
| `pack` (also global) | bounded |

## ErrorHandling
`pcall`, `xpcall`: constant; the called function runs under the guard. A guard abort passes through both. A builtin or
module function given to them is called through a Lua shim: MoonSharp's direct call leaves the VM's stack wrong.

## Math
All functions and constants: constant.

## Bit32
All functions: constant.

## Coroutine
| Builtin | |
|---|---|
| `create`, `wrap` | cap (16 live); Lua functions only |
| `resume` | only a live scope's own coroutines (and dead ones, which it refuses itself); resumed Lua runs under the guard |
| `status`, `running`, `yield` | constant |

## Core calls that run or pause Lua
| Call | |
|---|---|
| `require` | runs a file compiled at load, in a coroutine of its own under the caller's budget; 8 deep at most; never reads a file |
| `task.spawn` | queued, not run at once; a task counts in the 16 live coroutines until it ends, asleep or not |
| `wait` | only in a task's own body; anywhere else an error |
| `commands.register` | load only; its `run` is queued by `cmd`, never run at once |

## Removed besides the above
`load`, `loadsafe`, `loadfile`, `loadfilesafe`, `dofile`, MoonSharp's `require`, `package`, `getfenv`, `setfenv`. The IO, OS,
Debug, Dynamic and Json modules are never registered.
