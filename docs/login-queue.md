# Login queue

Alt+L presses Leave queue while the native action is available.

The native login queue waits for admission to a game session. The game owns joining,
server polling, admission and errors. Its videos are decorative and do not gate the
accessible controls.

The dialog contains one status text row, followed by **Leave Queue**. Initial focus
lands on the status. The row reads the native waiting message until a queue alert
arrives, then the native heading and current position, separated by a newline.
Total queue length is not displayed by the native visual and is not added here.

- Up/Down or Tab/Shift+Tab move between status and Leave Queue.
- Enter/Space on Leave Queue use the native button handler. Enter on the status
  invokes the dialog's default action, Leave Queue.
- Escape has no action, matching the native screen.

Leaving returns to the main menu through the game's handler. Duplicate submissions
are blocked while leaving; the status remains available for review. Native button
visibility, eligibility and screen interaction locks are preserved. Queue status is read live
without polling widget states or separately announcing each update.
Scoped silent focus restoration never takes focus from another root. Native
unregistration/destruction and ticker shutdown release the adapter.

`script/test-pause.ps1` includes declared Harmony target/injection and installed DLL
checks for this screen. Actual server queue updates, admission, leaving and audible
navigation require live verification.
