# Paging for the list

The list now shows 20 rows on a page.

## What changed

| File | Change |
|---|:---|
| `README.md` | One line about paging |

- [x] The list is cut into pages
- [ ] The page size is still fixed

## How a page is read

```mermaid
flowchart LR
  A[Request] --> B{Page given?}
  B -- yes --> C[Read that page]
  B -- no --> D[Read page 1]
```

```mermaid
sequenceDiagram
  Browser->>Api: GET /items?page=2
  Api->>Database: rows 21 to 40
  Database-->>Api: 20 rows
  Api-->>Browser: page 2
```

![The list with 20 rows](pictures/paging.png)

More in the [paging guide](https://example.com/paging).
