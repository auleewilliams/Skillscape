# UI Route Contracts

**Application:** Skillscape  
**Stack:** ASP.NET Core 10, Blazor Server, MudBlazor, EF Core + SQLite  
**Access** remains limited to local development with synthetic data. The
[FR-002 policy conflict](../../../docs/agent-workflow.md#known-document-conflicts)
must be resolved before deployment.
All routes and Blazor connections require direct HTTPS on loopback.
WebSocket connections require an origin. All supplied origins must match
the site's scheme, host and port. The [local security review](../plan.md#local-security-review)
also limits registration and editing to 100 skill rows, or the existing
saved count if higher. At the limit, disable **Add another skill** and
explain how to remove a row to make room.

---

## Navigation Structure

```
/ (Team Directory)
├── → /member/new        (Add Team Member)
└── → /member/{id}       (Team Member Profile)
       └── → /member/{id}/edit  (Edit Profile)
```

**Member identifiers**

`{id}` in every member route is the `TeamMember.Id` `Guid` defined in the
[data model](../data-model.md), rendered in its standard hyphenated form, for example
`/member/3f2504e0-4f89-11d3-9a0c-0305e82c3301` and
`/member/3f2504e0-4f89-11d3-9a0c-0305e82c3301/edit`. Page directives use the `guid`
route constraint (`@page "/member/{Id:guid}"`, `@page "/member/{Id:guid}/edit"`), so
the literal `/member/new` never matches the profile route. A value that is not a
valid `Guid` matches no member route and falls through to the application's
not-found handling. A missing or archived member shows "Member not found"
on the profile or returns the editor to the directory with that notice.

**Breadcrumbs / Back Links**

| Current Page       | Breadcrumb / Back Link         |
|--------------------|-------------------------------|
| Team Directory     | _(root — no back link)_        |
| Add Team Member    | ← Team Directory               |
| Team Member Profile| ← Team Directory               |
| Edit Profile       | ← Team Member Profile          |

---

## Routes

### `GET /`

**Page:** Team Directory

**Purpose:**  
The landing page shows active members, including those without skills. Members
are ordered by name. The directory distinguishes people with the same name
using their role, department and unique profile link.

**Data Required:**
- All active `TeamMember` records
- Associated `Skill` records per member (used for filter chips and inline display)
- Distinct skill names held by active members for the skill selector

**Key Interactions:**
- Show **Connecting…** in the disabled search field during prerendering. Accept text once the Blazor circuit is interactive so an early query cannot disappear when the page connects.
- Search names, roles, departments, skills and business applications using a literal case-insensitive substring after a 300 ms pause. Ignore surrounding whitespace. Highlight matches on each card. Rank skill and application matches by the best matching proficiency ahead of people matching only by their details.
- Offer up to ten active skill names starting with the search text. Choosing a suggestion moves the skill into the exact skill selector and clears the text field. Typing alone keeps partial matches.
- Select one exact skill or all skills. Rank skill matches by proficiency, Expert first, then by member name. Free-text name matches remain available when searching without a selected skill.
- With an exact skill selected, identify it in the result summary and emphasize its proficiency on each card. Further text and category filters narrow those results.
- Offer **All levels**, **Expert**, **Intermediate** and **Beginner** for an exact skill. Count active holders of that skill at each level across all pages, applying the text and category filters first. Changing the level resets the page. Changing or clearing the skill resets the level. Keep the selection through live updates and profile round trips in the same circuit, including when the count drops to zero.
- If the catalog includes a skill called "All skills", label the reset option "All skills (no filter)" and keep the skill's original spelling.
- Select Technical, Domain Knowledge or all categories. A selected category limits both the members and the skills shown on their cards. Combine the controls by intersection.
- Group skills by category and label their proficiency. Show up to three skills per category on compact cards, with the selected skill and text matches first. Expand long lists in place to see every skill in the selected categories.
- Page through 12 members at a time. Announce the new page and move focus to the results when paging. Changing filters returns to the first page without taking focus from the controls.
- Refresh open directories after a profile save or archive, keeping the viewer's filters and page when available.
- Select a skill on a card to start a fresh exact search across all active members. Clear the previous text, category and proficiency and return to page one. Make the action keyboard accessible and move focus to the updated results.
- Open the rest of the card to navigate to `/member/{id}`. The expand control stays independent.
- "Add Team Member" button — navigates to `/member/new`

**Navigation:**
- → `/member/{id}` (click any member)
- → `/member/new` (Add Team Member button)

**Empty / Error States:**
| Condition | Display |
|---|---|
| No team members exist yet and no filters are active | Friendly empty state with prompt to add the first member |
| Search / filter returns no results | "No members match your search" message, naming the exact skill if selected. Retain the filters even if the last holder removes the skill. |
| Data load error | Inline error alert with a retry action |

---

### `GET /member/new`

**Page:** Add Team Member

**Purpose:**  
Register a new team member. Captures name and an initial set of skills. On successful submission the user is redirected to the new member's profile page.

**Data Required:**
- Existing skill names (for autocomplete / tag suggestions when adding skills)

**Key Interactions:**
- Name (required), role and department (both optional), each up to 200 characters
- Start with one skill row. Each row needs a name. Remove all rows to save
  a profile without skills. Enter a new skill or choose from up to ten
  prefix suggestions used by active members. Omit names already in the
  form from suggestions.
- Show selected skills as removable chips. Choose proficiency for each skill.
  Choose a category for new skills and optionally specify a business application
  for Domain Knowledge. Reuse existing catalog details without changing them.
- "Save" button — validates and submits the form
- "Cancel" / breadcrumb back link — returns to Team Directory without saving

**Navigation:**
- On success → `/member/{id}` (newly created member)
- On cancel → `/`

**Empty / Error States:**
| Condition | Display |
|---|---|
| Name left blank | Inline validation error on the name field |
| Duplicate name | Inline warning: "A member with this name already exists" (non-blocking — allow save) |
| Duplicate skill after trimming and normalizing case | Warn "You've already added this skill" and keep the form open |
| Shared skill has a different category or business application | Save nothing. Focus the alert, show the shared details and an explanation on each affected row and keep the rest of the draft. A second Save accepts them. Ignore differences in letter case. |
| Save fails (server error) | Focus the error alert above the form, preserve the draft and allow retry without a partial save |

---

### `GET /member/{id}`

**Page:** Team Member Profile

**Purpose:**  
Read-only view of a single team member's full skill profile.

**Route Parameter:**
- `{id}` — `Guid` primary key of the `TeamMember` record (see [data model](../data-model.md)); constrained as `{id:guid}`

**Data Required:**
- Active `TeamMember` matching `id`, including name and any role and department
- All assignments with their `Skill` records, independent of directory filters

**Key Interactions:**
- "Edit Profile" button — navigates to `/member/{id}/edit`
- Show Technical followed by Domain Knowledge. Omit empty categories.
  List all skills alphabetically within each section, with the original
  display name, optional business application and proficiency on each
  chip. Selecting a chip opens the directory with a fresh exact skill search
  just as on a directory card. It never changes the assignment.
- Refresh the open profile after a save or archive for this member on the same host.
- Back link — return to the directory with its filters and page in the same circuit.

**Navigation:**
- → `/member/{id}/edit` (Edit Profile button)
- → `/` (back link with existing filters or a new search from a skill)

**Empty / Error States:**
| Condition | Display |
|---|---|
| Loading | Announce the pending read without showing a previous member's details |
| `id` not found or archived | "Member not found" message with a link back to Team Directory and no edit action |
| Member has no skills | Empty skills section with a prompt linking to the edit page |
| Data load error | Inline error alert with a retry action |

---

### `GET /member/{id}/edit`

**Page:** Edit Profile

**Purpose:**  
Edit an existing team member's profile — add new skills, remove existing skills, or update skill details.

**Route Parameter:**
- `{id}` — `Guid` primary key of the `TeamMember` record (see [data model](../data-model.md)); constrained as `{id:guid}`

**Data Required:**
- `TeamMember` record matching `id` (pre-populates the form)
- All associated `Skill` records for that member (pre-populates the skill list)
- Skill names in active use (for autocomplete suggestions)

**Key Interactions:**
- Name, role and department — editable, pre-filled with current details
- Skills input — type-ahead autocomplete; existing skills shown as removable chips; new skills can be added
- Remove chip (×) — removes a skill from the member's profile
- "Save" button — applies the same validation, duplicate and shared skill warnings as registration and saves all changes together
- "Archive Member" opens a confirmation dialog identifying the saved member.
  Cancel or Escape keeps the draft. Confirmation hides the member from the
  directory and search, retains the saved profile and skills and discards
  unsaved edits. There is no restore action.
- "Cancel" / breadcrumb back link — discards changes and returns to profile view

**Navigation:**
- On success → `/member/{id}` (same member's profile)
- On confirmed archive → `/`
- On cancel → `/member/{id}`

**Empty / Error States:**
| Condition | Display |
|---|---|
| `id` not found or archived | Return to Team Directory and show "Member not found" |
| Name cleared / blank | Inline validation error on the name field |
| Save fails (server error) | Focus the error alert above the form and preserve unsaved edits for retry |
| Archive fails (server error) | Focus the alert, keep the draft and allow the user to try again |
| Concurrent edit or archive of a stale version | Focus the alert, keep the draft and offer to reload the current profile |
