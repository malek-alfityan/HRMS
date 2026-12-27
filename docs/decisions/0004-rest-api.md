# 0004: REST API

Status: accepted (Phase 7)

## Decision

- The API is under `/api/v1`. The version is part of the address; there is no versioning library while there is one version.
- API controllers are in `HRMS.Web/Api` and call the same use cases as the pages, with the same permissions. A record
  outside the scope of the user answers 404, like on the site.
- Requests and answers have their own records, so a change to a page does not break a program that uses the API.
- The API uses the login cookie of the site. A request that changes data also needs the anti-forgery token: take it from
  `GET /api/v1/antiforgery-token` and send it in the `RequestVerificationToken` header. `/swagger` does this by itself.
- To change or delete a record, send the `version` that came with it. If someone saved the record in between, the answer
  is 409 and nothing is lost.
- Leave requests can be read and submitted. Changing, cancelling and deciding them is done on the site only.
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
| 429 | More than 100 requests in a minute. `Retry-After` says how many seconds to wait. |
| 500 | Unexpected. `referenceNumber` is the number to look for in the logs; no technical details. |

## Why

- Cookies and not JWT: the site and the API are one application, so a second way to sign in would only be more to
  protect. A mobile app or another system would need tokens; they can be added then.
