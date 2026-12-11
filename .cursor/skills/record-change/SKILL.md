---
name: record-change
description: >-
  Writes a person-visible site change into the commonplace book and follows
  that app's live-data notes. Use when changing a Pi site, its behavior, or
  its saved data, or when a person using the site would notice. Skip
  refactors, dependency bumps, and deploy-only edits.
---

# Record a change in the commonplace

The book is `D:\Coding\pi_scripts\commonplace`. Each app has `commonplace/apps/<id>.md`. The Live data section of that page is how you read and write the app's data. Follow it.

## When to write

Write when a person using the site would notice the change. Skip a refactor, a dependency bump, or a deploy-only edit.

Do this before you finish the task. Also add the catalog changelog line the site's deploy rule already requires. The two sentences can match.

## Which page

| Repo | id | Page |
| --- | --- | --- |
| `D:\Coding\pi_scripts` | `home` | `commonplace/apps/home.md` |
| `D:\Coding\TimeCapsule` | `timecapsule` | `commonplace/apps/timecapsule.md` |
| `D:\Coding\Sub3` | `sub3` | `commonplace/apps/sub3.md` |
| `D:\Coding\Todo` | `todo` | `commonplace/apps/todo.md` |
| `D:\Coding\Cleanup` | `cleanup` | `commonplace/apps/cleanup.md` |
| `D:\Coding\Books` | `books` | `commonplace/apps/books.md` |

Open that page and read Live data before you touch the app's files or API. Do not drop fields you were not asked to change. Do not edit live files on the Pi over SSH. Use the site's API when the page says the server merges.

## The entry

Insert this at the top of `## Changes`, newest first. The date is the day of the change.

```markdown
### 2026-12-11

One or two sentences about what a person using the site would notice.
```

If the place the data lives changed, update Live data in the same edit. Do not put secrets in the book.

## A new app

Add `commonplace/apps/<id>.md` with Live data and an empty `## Changes`. Link it from `commonplace/index.md`. Add a row to the table above.

## Copies of this skill

The source is `D:\Coding\pi_scripts\skills\record-change\SKILL.md`. Each app repo keeps `.cursor/skills/record-change/SKILL.md`, and `.cursor/rules/record-change.mdc` points at it.

If you change this skill, update the source, then copy both files into Time Capsule, Sub 3, Todo, Cleanup, Books, and this repo's `.cursor` folders. The rule source is `D:\Coding\pi_scripts\rules\record-change.mdc`.
