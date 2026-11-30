# 0013. Guardians as contacts, no parent logins in Phase 1

- **Status:** Accepted
- **Date:** 2026-11-23

## Context

Most players are minors. Parents need team announcements and the schedule, but nearly all of that can reach them by email. Every account is one more thing to secure and support. Every field about a child is data the club is responsible for.

## Decision

- **Players never get logins.**
- **Parents don't log in in Phase 1.** A `Guardian` is a contact on a player record: name, email and relationship. Guardians receive announcement emails, with an unsubscribe link in every email. Parent logins are reconsidered in Phase 3, when RSVPs give parents something to do in the app.
- **Minimal data about minors.** For a player, the app stores only name, grad year, jersey number and positions. For a guardian, it stores name, email and relationship. No birthdates, addresses, phone numbers or medical information.
- Only coaches, team managers and club admins sign in.

## Consequences

- Fewer accounts, a smaller attack surface, and less personal data to protect.
- Invitations in Phase 1 are for staff and admins only.
- When parent logins arrive, a guardian contact can be linked to an account by email without changing the player data.
- **Announcements are one BCC email per team** (split into batches of 50, the most one message can carry). The free Azure-managed sender allows only 10 emails an hour per subscription and can't be raised, so a separate email for each of ~30 contacts isn't possible. Nobody sees the other addresses, and replies go to the staff member who posted.
- Because everyone gets the same email, the unsubscribe link identifies the announcement, not the person. The guardian confirms their address, and only addresses of guardians on that team can be opted out through it. Opting out applies to that address across the club. With a verified custom domain (100 emails an hour and up), each guardian could get their own email and a one-click link (`Guardian.UnsubscribeToken`).

## Alternatives considered

- **Parent accounts now:** parents could view the roster and schedule in the app, but the gain over email is small until RSVPs, and it adds invitations, support and more personal data.
