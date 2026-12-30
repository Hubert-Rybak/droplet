# Droplet in 40 seconds

The [film](droplet.mp4) uses kinetic type and an original instrumental score. All information appears on screen.

| Time | What happens |
| --- | --- |
| 0–6 s | A falling drop sends out concentric waves. The title asks “What did your tests touch?” |
| 6–10 s | Calling `Quote.Price(4)` takes the normal return. The negative-count exception stays dark. |
| 10–17 s | The CLI [runs the fixture](../README.md#custom-runners) without the `negative` argument. Two of four lines and one of two branches are covered. The 100% branch gate fails with exit code 3. |
| 17–20 s | With `negative`, the runner also calls `Quote.Price(-1)` and catches the expected exception. Both outcomes are covered. The branch gate passes and the command exits 0. |
| 20–26 s | A grid lights up as processes write the same shared hit map. Each probe owns one byte. |
| 26–36 s | Median wall times for Droplet 0.1.0 and Coverlet Console 6.0.4 appear in milliseconds. One call took 760 vs 1,214 ms. The generated 1,000-method workload took 615 vs 1,478 ms. The [original benchmark](https://github.com/Hubert-Rybak/droplet/tree/27f178b21a21b6dfdebe7246d283abf36f44e1f8/benchmarks) includes all workloads and raw samples. |
| 36–40 s | The Droplet mark, Blood credit and repository address appear. |
