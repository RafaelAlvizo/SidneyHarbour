# Dedicated house seating: H0/H1 regression

Verified October 30, 2026.

## Correction

The previous implementation classified sitting as `Enter`. If interior membership was temporarily unavailable, the server could run its exterior-door check and return **Move closer to the front door**, as shown in H0. Sitting now uses a distinct `Sit` action; it never invokes entry's door-distance validation.

- Owners sit immediately in their own house without a network permission request, including while their server membership value is temporarily empty.
- For visitors, the `Sit` policy grants permission whenever entry is allowed. It ignores Other, Decorate, Chores, and Closet toggles.
- The server still requires a visitor's existing admission to the selected house and a position inside it. A sitting request cannot acquire admission, enter from outside, or renew the entry grace period.
- Turning Other off does not interrupt sitting or prevent sitting again. Revoking entry still ends sitting and evicts the visitor. Other actions retain their existing restrictions.
- The panel now states: “Visitors who can enter can sit. You always have full access.” See [the updated panel](house-security-help.png).

The action was appended to preserve the existing action values. No saved permission field or migration is needed. The multiplayer protocol is now `SidneyOnline/10`, so older copies cannot silently apply the previous seating/door logic. **Host and visitors must all use the updated version.**

## Results

The full isolated LAN suite passed **1,894 checks with zero failures** across three players and three houses.

- All **150 seating checks** succeeded without a new door-distance or permission refusal. **103** ran with Other off. Real existing seating and temporary real chair/sofa models covered the living room, kitchen, bedroom, and both sofa cushions.
- **57 owner seating checks** confirmed immediate sitting without a pending permission request. Three additional regressions cleared owner membership temporarily and confirmed sitting still worked; normal occupancy subsequently recovered.
- Owners sat in Public, Friends, Selected, and Private modes online and in Solo.
- Six exterior sitting requests were correctly refused through interior checks and could not grant entry or membership.
- Both visitors remained seated when Other was turned off and could sit again with it off. Revoking entry correctly ended sitting and evicted them.
- Reciprocal visits, internal doorway pauses, independent action restrictions, decorating validation/revocation, reconnect, saved policy restoration, and fall recovery passed.
- Each role passed a 3,072-decision authorization matrix covering all privacy modes, all action-toggle combinations, owner binding, friendship, and selected-player status. Positive friendship cases use synthetic inputs to the production authorization helper; real account friendship lookup and Relay were not exercised by these isolated LAN tests.
- Runtime scripts (197 files), the runtime editor configuration, and editor scripts (49 files) compiled without errors. See `compile-checks.txt`.

Per-role check files are saved beside this report. Full run: `LocalToolData/HouseSecurity/run-20261030-095340`.

## Local Windows update

`Builds/Windows/SidneyHarbor_Data/Managed/Assembly-CSharp.dll` was replaced with the exact runtime assembly that passed the suite. The installed SHA-256 matches the tested assembly. Validation used Unity's bundled C# compiler and installed Netcode IL postprocessors with a refreshed copy of the current Windows assets; it did not require rebuilding scene assets in the editor. Normal player saves were not modified.

The previous runtime is backed up at `LocalToolData/HouseEntry/WindowsBackup-DedicatedSeating-20261030-100252/Assembly-CSharp.dll`. See `windows-runtime-update.json` for paths and verification hashes.

To rerun the acceptance suite against the updated local Windows copy:

```powershell
& Tools/test_house_security.ps1 -Exe Builds/Windows/SidneyHarbor.exe
```
