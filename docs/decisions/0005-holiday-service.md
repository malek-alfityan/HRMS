# 0005: Public holidays from an external service

Status: accepted (Phase 7)

## Decision

- The holidays of Jordan come from [Calendarific](https://calendarific.com/api-documentation). Only the official ones are
  requested (`type=national`).
- They are suggestions on the page Public holidays > Suggested holidays. HR chooses each one before it is added, because the dates of the religious holidays are estimates
  until they are announced. The normal rules for adding a holiday apply.
- The service writes "(Provisional)" after the name of such a holiday. The page shows it as "(estimated)" next to the date,
  and it is not saved with the name.
- The code that knows Calendarific is one class, `CalendarificHolidays`. The rest of the system sees only
  `IHolidaySuggestions`, so another service can take its place.
- We send the country, the year and the API key. No data of the company or its employees leaves the system.

## When the service fails

A request may take 10 seconds. When the service is down, slow, refuses the key, reached its limit or sends something we
cannot read, the user sees one clear message and the logs say why. The rest of the site does not depend on it.
There is no automatic retry: a failed request counts too, and the free plan has 500 requests a month.

## The API key

The key is a secret. It is not in `appsettings.json`, in the logs or in the repository. On a developer machine:

```
dotnet user-secrets set "Hrms:HolidayApi:ApiKey" "<the key>" --project src/HRMS.Web
```

On a server, set the environment variable `Hrms__HolidayApi__ApiKey`. Without a key the site works, and only the
suggestions are not available.

## Why not another service

Nager.Date is free and needs no key, but it does not have Jordan.
