# Run-start summary

Alt+X closes the run introduction from any row.

The native summary opens after world initialization for a new Ranked Run or Daily
Challenge outside the hub. Resumed runs suppress it. The native visual shows only
when it has modifier entries.

The accessible dialog uses the native run type as its title without repeating it
in a text row. Its rows contain the rank or challenge name and each visible
modifier's native name and description, followed by
the native Close button. There is no nested list. Text uses the native localization contexts and shared
icon formatting.
Names come from the same helper data, in the same order, as the native effect rows;
descriptions still come from the prepared native localized text. Unnamed regular-rank
helpers omit the name rather than inventing one. Ranked/challenge and Daily Challenge
introductions both follow this rule.

- Up/Down and Tab/Shift+Tab move through the dialog rows.
- Enter, or Enter/Space on Close, and Escape close through the native handler.
- Actions use initial key-down without held-key repetition.

The dialog mounts after the native modifier data is prepared, without waiting for
the visual intro. Native intro-completion input-layer bookkeeping is dispatched once
at that point; the fade continues independently. Closing retires the animation before
calling the original native close callback. Native visibility, modal interaction and
button availability remain authoritative. Text/state refreshes retain the dialog and
its rows without restoring focus every frame. Native destruction removes the root.

On 2026-12-05, built/installed with zero warnings/errors, hotloaded generation 10
with matching loaded/disk module timestamps, and reopened the native introduction
in the existing Witt's Challenge run. Live rows read Roll The Dice and Vestige Shuffle
before their native descriptions. Closed through the native callback and left the
run active. All 131 native refresh/lifecycle/installation checks passed; verification
did not start a new run or change its configuration.

The duplicate-title correction built/installed cleanly and passed all 131 native
refresh/lifecycle/installation checks. After hotloading generation 11, live inspection
verified Inkwell Dive remains the dialog title, the first content row reads Rank 3,
and no repeated run-type row remains. Left the corrected dialog open in the existing run.
