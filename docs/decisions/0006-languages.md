# 0006: English and Arabic

Status: accepted (Phase 8)

## Decision

- The site has two languages. The first visit is in English, whatever the language of the browser. The button next to
  the bell (inside the menu on small screens) and on the sign-in page changes it, and a cookie keeps the choice in that browser for a year.
- The button keeps what the user typed, and the errors of a form that was sent appear in the other language. For this the
  browser sends the form again with a mark (`FormLanguage`), and the actions then save nothing. Passwords and a chosen photo
  are not sent, so the user enters them again.
- In Arabic the whole page goes from right to left (`dir="rtl"` and the RTL file of Bootstrap). Our own styles use
  `inset-inline`, `margin-inline` and similar, so one file serves both directions.
- There is one set of pages. The English text is the key, and `Texts.ar.resx` holds the Arabic: `T("Hire date")`.
  A text without a translation appears in English, and `ArabicTextTests` fails until it is added.
- The Domain and the Application write their messages in English and know nothing about languages. The Web project
  translates a message when it shows it (`Texts.Translate`), also when it has a value inside, such as a name.
- Names of employees, departments, positions and leave types are data. They appear as they were entered.
- Dates are numbers in both languages (`28/12/2026`, day first), with the digits 0-9 and the Gregorian calendar.
  A date field of a form is drawn by the browser, in the order of the browser's own language.
- The API answers in English, unless the caller sends the language cookie.

## Report files

Export CSV asks for the language of the file, because its reader may not be the user. It changes the column titles and the
statuses. Dates in the file are `yyyy-MM-dd`, so that Excel reads them as dates in every language.

## Search and order in Arabic

- Searching for an employee ignores the forms of a letter: أ إ آ are the same as ا, ة as ه, and ى as ي. "احمد" finds "أحمد".
  It is done in `EmployeeQueries.SearchByNameOrNumber`, because no collation of SQL Server treats these letters as equal.
- Other searches, such as departments, compare the text as it is written.
- Lists are in the order of the English name in both languages, because every record has one and the Arabic name is optional.
