# Isolated first-run migration UI

This Python/Windows proof uses a real application-owned HWND, raw Windows messages and app-owned screenshots. It never interacts with the actual legacy WPF profile. The setup creates unique explicit TEMP profiles with a synthetic-fixture.marker and passive fixture data. Use a separate output folder:

    python setup-fixtures.py <repo-root> <proof-output>
    python native-ui.py <repo-root> <proof-output> <candidate-exe> accept
    python native-ui.py <repo-root> <proof-output> <candidate-exe> decline
    python native-ui.py <repo-root> <proof-output> <candidate-exe> conflict

The native migration gate validates the TEMP fixture root only under --capture-test --page legacy-migration-proof. Other capture tests and production always retain their own independent expected profile behavior. External pointer interaction is sent only to HWNDs whose owning process is independently matched. Synthetic BMP files create real copy work without exposing live data. For cancellation and retry, use add-cancel-fixture.py and the cancel2 case. Keep the old hashes and marker/result assertions. A completed core migration is not claimed a successful UI cancellation if a copy finished before the button could be hit.
