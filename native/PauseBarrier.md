# Multiplayer pause barrier

In hosted sessions, an accepted pause command creates a transient barrier on
the server's shared clock. The server publishes the command's tick boundary
and continues networking while holding further clock advancement. Every player
who was already in game must acknowledge after applying that command. When all
have acknowledged, the server releases the barrier. A participant who
disconnects or desyncs is removed from the wait. Pauses retain their normal map/faction scope; the shared
clock hold temporarily affects every colony.

After five seconds the host can release a stuck barrier manually. This resumes
clock advancement, but does not remove or reorder the scheduled pause command.
Dedicated standalone servers do not enable the barrier because they do not yet
have an administrator recovery control. Replays and saved commands do not retain
barrier identifiers. Protocol 59 requires matching client and server builds.

The idle path adds a server-side null check and a small live-command transport
field; it performs no pawn scanning, extra simulation work or clock sampling.
The barrier itself requires in-game testing under lag, disconnect, reload,
long-event and independently timed-map conditions.
