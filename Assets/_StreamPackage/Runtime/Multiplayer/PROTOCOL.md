# Multiplayer protocol

For whoever works on the server. Everything is JSON. The server listens on one port (7777) for both TCP and UDP.
Times are in seconds unless noted, distances in metres, rotations are quaternions `[x, y, z, w]`.

## Joining

The signaling server's `launch` message decides between one player and multiplayer:

```json
{ "type": "launch", "scene": "Streaming", "session": { "id": "s1", "name": "Ravi", "port": 7777, "key": "secret" } }
```

Without `session`, or without its `key`, the scene is started for this player alone. The multiplayer server has the same
address as the signaling server. `key` is a secret per player and stays valid for the whole session, so a player who loses
the connection joins again with it.

## TCP: what must arrive

One message per line. The name is in `t`.

| Player to server | Fields | |
| --- | --- | --- |
| `join` | `k`, `spawns` | The key, and how many spawn points the scene has |
| `ready` | `box`, `route`, `start` | The player's object is in the scene. `box`: centre x y z and half size x y z. `route`: x y z of points along the road, or `[]` |
| `event` | `n`, `v` | Name and text, to be passed on to the other players |
| `beat` | | Every second |
| `bye` | | Left on purpose |

| Server to player | Fields | |
| --- | --- | --- |
| `joined` | `id`, `object`, `spawn`, `pose` | `object`: name in the Objects list, `""` = default. `spawn`: from 1, 0 = none free. `pose`: x y z and rotation where the player left off, or `[]` |
| `game` | `started`, `waiting`, `players` | After every change. `waiting`: names of players who are not in the scene yet. `players`: `{id, name, object, spawn, connected}` |
| `event` | `id`, `n`, `v` | `id`: who sent it |
| `hit` | `a`, `b`, `p`, `speed` | Two players touched: their ids, the point, metres per second |
| `beat` | | Every second. The player connects again after 5 seconds without any message |
| `denied` | | Unknown key: the session is over |

## UDP: what the next packet replaces

| Packet | Fields | |
| --- | --- | --- |
| `move`, 30 a second, to the server | `k`, `ts`, `p`, `r`, `v`, `w`, `ping`, `s` | `ts`: the player's own clock. `v`: velocity. `w`: newest `world` version that arrived. `s`: values as `[name, value, name, value...]`, at most 32, 200 characters each |
| `snap`, 30 a second, to the player | `d`, `e`, `h` | `d`: every connected player `{id, ts, p, r, v, score, collisions, progress, s}`. `e`: this player's last `ts`. `h`: milliseconds it waited on the server |
| `world`, until `w` confirms it | `v`, `weather`, `timeOfDay`, `wind`, `visible`, `obstacles` | The instructor's settings |

Nothing is encrypted. It is made for a trusted local network.
