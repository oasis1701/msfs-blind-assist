# G1000 path readout rules — rules in full

Each section is the complete text of one rule. Its one-line form, under the same ID, is in `.claude/rules/g1000-path.md`, which Claude Code loads when it reads matching code. Background: [da40.md](../da40.md).

One key says where the aeroplane is against its paths (output Ctrl+N, the owner's request and key, 2026-12-31, after flying KPDK to KCHA and its RNAV 02). It is for every aircraft on the stock G1000, and one line is all an aircraft needs: `G1000PathReadout.SayAsync` from its `HotkeyAction.ReadNavPath` case.

## G1P-1

**The signs disagree, and a flipped one sends the pilot the wrong way.** Read in msfs-avionics-mirror, 2026-12-31:

- `GPS WP CROSS TRK` is negative to the right of course: `GpsSynchronizer.onXtkChanged` writes the cross track times -1. Seen in flight as -0.023 NM while closing on the 022 course from its right.
- `NAV CDI` is positive with the aeroplane left of the FRONT course (`APNavDirector`, `APBackCourseDirector`). With the nose more than 90 degrees from the localizer's course and the needle on the scale, the back course is being flown: the sides are turned round and the glideslope is left out. Off the scale it may as well be a downwind for the front course, so it says "Full scale off localizer." with no side.
- `NAV GLIDE SLOPE ERROR` is positive above the glideslope.
- `L:WTAP_VNav_Vertical_Deviation` and `L:WTAP_GP_Vertical_Deviation` are the path minus the aeroplane, so positive is below the path. The MFD's V DEV shows the first times -1 (`VNavDataProvider`), so "-17 FT" there is 17 feet below it. BA reads that line as drawn.

**One way of saying it: the aeroplane's place against the path** ("17 feet above VNV path", "0.2 dots right of localizer"), as in a controller's radar talk-down, and ", armed" when it is waiting. The first version said "high" and "low" for a path being flown and "above you" for one still ahead; the owner found the two together confusing, and "low" in the cruise, level and waiting for the descent, a mistake (2026-12-31). The VNV figure is said in full, 9,359 feet in the cruise that day; "more than 1000 feet" is the glidepath's alone, since the G1000 holds its figure there. A needle's dots are the PFD rows' dots, 2.5 at full scale. A course closer than a tenth of a mile is in feet, since a tenth is 600 feet and a runway is often 150 wide.

Not yet heard in flight: the localizer, the glideslope and the back course.

## G1P-2

**A figure that is there is not always a path.** Parked at KCHA after the landing, both deviations still had a value (17.7 and -8.2 feet). The PFD drops the glidepath at a distance of 0 or less, and the MFD shows V DEV only with the path active or, near the top of descent, a bottom of descent still ahead. The readout asks the same of them, without the MFD's one minute, so the path is there to read all through the cruise. With no path at all the G1000 writes 2^53 feet. Once GP or GS is captured the VNV path is over, as on the PFD. With the CDI on a NAV radio both screens show the VNV path only while the autopilot is flying it, and so does the readout: the figure goes on, and beside an ILS flown by hand it would contradict the glideslope.

Sideways the same trap is a cross track of exactly 0. `NavdataComputer.computeTrackingData` writes it on a leg flown on a heading (a radar vector, a SID's first leg) and whenever LNAV is not tracking, so it is "No course", never "On course".

## G1P-3

**One read per press, not the batch cache** (compare DA40A-17). The figures belong together, nothing else uses most of them, and a glidepath moves several feet in the cache's second. `ReadG1000PathAsync` answered in 10 ms. SimConnect fills the struct by position, so a field out of order moves every later one; `G1000PathReadoutTests` compares the two. The G1000 writes its L:vars' feet through a unit, so as plain numbers (DA40S-3) they are metres: 17.7 feet read 5.4.
