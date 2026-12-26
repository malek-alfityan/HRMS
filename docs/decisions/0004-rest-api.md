# 0004: REST API

Status: accepted (Phase 7)

## Decision

- The API is under `/api/v1`. The version is part of the address; there is no versioning library while there is one version.
- API controllers are in `HRMS.Web/Api` and call the same use cases as the pages, with the same permissions. A record
  outside the scope of the user answers 404, like on the site.
- Requests and answers have their own records, so a change to a page does not break a program that uses the API.
- The API uses the login cookie of the site. A request that changes data also needs the anti-forgery token.
- The documentation is at `/swagger`, in Development only.

## Errors

Every error is Problem Details (JSON) with the same message a page would show. `ErrorController` writes them in one place.

| Status | Meaning |
| --- | --- |
| 400 | A value is not valid, or a business rule is broken. `errors` names the field when there is one. |
| 401 | Not signed in. |
| 403 | Signed in, but not allowed. Also a user who must change their password first. |
| 404 | No such record, or outside the scope of the user. |
| 409 | Someone else changed the record, or a unique value is already used. |
| 500 | Unexpected. `referenceNumber` is the number to look for in the logs; no technical details. |

## Why

- Cookies and not JWT: the site and the API are one application, so a second way to sign in would only be more to
  protect. A mobile app or another system would need tokens; they can be added then.
