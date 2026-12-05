# Domain notes: assumptions and gaps in roadmap step 2

The spec is silent or ambiguous on the points below. These are the choices made in code; confirm or change them and log it in the spec's decision log.

| # | Topic | Choice in code | Rule |
|---|---|---|---|
| 1 | UC-01 mentions price on creation | Pricing is not implemented yet; bookings are created without price | BR-20 to BR-28 (next release) |
| 2 | Start alignment | Only the duration must be a multiple of 30 minutes; the start time may be any minute | BR-02 |
| 3 | Duration for dedicated desks and private offices | Same maximum as rooms and booths (8 h); no half/full-day restriction | BR-03 |
| 4 | Booking crossing local midnight | Rejected as outside opening hours; opening hours cannot extend to 24:00 | BR-04 |
| 5 | Cleaning buffer | Applied after meeting rooms only, symmetric on both bookings being compared | BR-06 |
| 6 | Pending booking after 15 min but before the background job runs | No longer holds the space; cannot be confirmed; the job later marks it Expired | BR-09 |
| 7 | Cancelling an expired-but-not-yet-marked Pending booking | Allowed | BR-09 |
| 8 | Attendees | Only validated against capacity for meeting rooms; at least 1 everywhere | BR-12 |
| 9 | Blocked member (BR-31) | Domain exposes `BlockedUntil` and rejects creation and confirmation; the rule that blocks (3 no-shows in 30 days) comes with the cancellation release | BR-10, BR-31 |
| 10 | Space relocation on maintenance | Not implemented; defined in v0.8 | BR-07 |
| 11 | Cross-tenant access | Space not found in the tenant is reported as `SpaceNotFound`; a member or booking of another tenant as `CrossTenantOperation` | BR-40 |
| 12 | Tenant-level cancellation policy | Not modeled yet | BR-30 to BR-34 |
