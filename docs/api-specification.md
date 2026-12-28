# REST API

The API gives programs the employees, departments and leave requests, with the same rules and permissions as the site.
Why it works this way is in [decision 0004](decisions/0004-rest-api.md).

- Address: `https://<the site>/api/v1`. The version is part of the address.
- Requests and answers are JSON. Dates are `yyyy-MM-dd`, statuses are words such as `"Active"`.
- In Development, `/swagger` shows every address with its fields and can send requests.

## Signing in

The API uses the login cookie of the site. Open `/swagger` in a browser where you are signed in, or keep the cookie of the
sign-in page in your program. Without it the answer is 401.

A request that changes data (POST, PUT, DELETE) also needs the anti-forgery token. Ask for it once after signing in, and send it in
the header `RequestVerificationToken`. `/swagger` does this by itself.

```http
GET /api/v1/antiforgery-token

200 OK
{ "token": "CfDJ8..." }
```

## Addresses

| Method | Address | Purpose | Who |
| --- | --- | --- | --- |
| GET | `/antiforgery-token` | The token for requests that change data | Every signed-in user |
| GET | `/employees` | List with filters, order and pages | HR Manager, HR Officer and Auditor: everyone. Department Manager: self and direct reports |
| GET | `/employees/{id}` | One employee | As above, and an employee their own record |
| GET | `/employees/options` | Departments, positions and managers to choose from | HR Manager, HR Officer |
| POST | `/employees` | Add an employee | HR Manager, HR Officer |
| PUT | `/employees/{id}` | Change the details | HR Manager, HR Officer |
| DELETE | `/employees/{id}?version=` | Soft delete of a record added by mistake | HR Manager |
| GET | `/departments` | List, with `search` and `isActive` | HR Manager |
| GET | `/leave-requests` | Your own requests (`view=Mine`), or those that wait for your decision (`view=Waiting`) | `Mine`: every role except Admin and Auditor. `Waiting`: HR and Department Manager |
| GET | `/leave-requests/{id}` | One of your own requests, with the decisions | The owner |
| GET | `/leave-requests/options` | The leave types, with your balance | Every role except Admin and Auditor |
| POST | `/leave-requests` | Submit a request for yourself | Every role except Admin and Auditor |

A record that you may not see answers 404, the same as one that does not exist. Transfers, status changes and leave decisions are
done on the site only.

## Reading a list

```http
GET /api/v1/employees?search=lina&status=Current&sort=Name&page=1&pageSize=2

200 OK
{
  "items": [
    {
      "id": 3,
      "employeeNumber": "EMP-0003",
      "name": "Lina Saleh",
      "department": "Information Technology",
      "position": "IT Manager",
      "status": "Active",
      "hireDate": "2022-12-27"
    }
  ],
  "page": 1,
  "pageSize": 2,
  "totalCount": 1,
  "pageCount": 1
}
```

| Parameter | Meaning |
| --- | --- |
| `search` | Part of the number, the name (English or Arabic) or the work email |
| `departmentId`, `status` | Filters. Without `status` the list has everyone whose service has not ended |
| `sort`, `descending` | The order |
| `page`, `pageSize` | From 1, and up to 100 records a page (10 when left out). A page past the end gives the last page |

## Adding and changing

```http
POST /api/v1/employees
RequestVerificationToken: CfDJ8...
Content-Type: application/json

{
  "firstName": "Huda",
  "lastName": "Omari",
  "workEmail": "huda.omari@example.com",
  "employmentType": "FullTime",
  "hireDate": "2027-01-03",
  "status": "Probation",
  "departmentId": 2,
  "positionId": 4,
  "managerEmployeeId": 3
}
```

The answer is 201 with the new employee, and `Location` holds its address. The system chooses the employee number.

To change an employee, read the record, then send **every** detail back together with its `version`:

```http
PUT /api/v1/employees/5
RequestVerificationToken: CfDJ8...
Content-Type: application/json

{
  "firstName": "Huda",
  "lastName": "Omari",
  "workEmail": "huda.omari@example.com",
  "phone": "+962790000000",
  "employmentType": "FullTime",
  "version": "AAAAAAAAB94="
}
```

If someone saved the record after you read it, the answer is 409 and nothing changes. Read it again and repeat the change.

## Submitting leave

```http
POST /api/v1/leave-requests
RequestVerificationToken: CfDJ8...
Content-Type: application/json

{ "leaveTypeId": 1, "startDate": "2027-02-07", "endDate": "2027-02-09", "reason": "Family visit" }
```

The answer is 201 with the request, its working days and its status. The employee always comes from the sign-in, so nobody can send
a request for someone else.

## Errors

Every error is Problem Details (`application/problem+json`). `detail` is the message a page would show.

```http
GET /api/v1/employees?pageSize=500

400 Bad Request
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "One or more validation errors occurred.",
  "status": 400,
  "errors": { "PageSize": ["The page size must be between 1 and 100."] },
  "traceId": "00-2d2e422b6b458ea6ce48ea20ae771f8d-fce83aad3005c321-00"
}
```

| Status | Meaning |
| --- | --- |
| 200, 201, 204 | Done. 201 for a new record, 204 for a delete |
| 400 | A value is not valid, a business rule is broken, or the anti-forgery token is missing. `errors` names the field when there is one |
| 401 | Not signed in |
| 403 | Your role may not do this, or you must change your password first |
| 404 | No such record, or you may not see it |
| 409 | Someone else changed the record, or a unique value is already used |
| 429 | More than 100 requests in a minute. `Retry-After` says how many seconds to wait |
| 500 | Unexpected. `referenceNumber` is the number to look for in the logs |

The messages are in English, unless the request has the language cookie of the site.

## The outside service

The site itself calls one outside API, Calendarific, for suggestions of public holidays. See
[decision 0005](decisions/0005-holiday-service.md).
