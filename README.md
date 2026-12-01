# Author: Josef Červenka

---

## API Endpoints

### Users

| Method | Endpoint | Authentication | Description |
|---|---|---|---|
| `POST` | `/api/user` | Public | Register a user; sets the authentication cookie and returns `201 Created`. |
| `POST` | `/api/user/login` | Public | Log in; sets the authentication cookie and returns `200 OK`. |
| `POST` | `/api/user/logout` | Required | Log out and clear the authentication cookie. |
| `GET` | `/api/user/current` | Required | Return the current user's profile. |

### Lost items

| Method | Endpoint | Authentication | Description |
|---|---|---|---|
| `GET` | `/api/lost-items?skip={skip}&take={take}&search={search}` | Public | Search/list unclaimed items. `search` is optional; results exclude the current user's own items. |
| `GET` | `/api/lost-items/{id}/picture` | Public | Return the item's image. Returns `404` if no image is available. |
| `POST` | `/api/lost-items` | User identity required | Create an item using `multipart/form-data`: `Name`, `Description`, `LostLocation`, `StatusId`, optional `Image`. |
| `POST` | `/api/lost-items/{id}/claim` | Required | Claim an unclaimed item. |
| `POST` | `/api/lost-items/{id}/return` | Required | Mark the reporter's claimed Lost/Found item as Returned. |
| `GET` | `/api/lost-items/mine?skip={skip}&take={take}` | Required | List the current user's reported Lost/Found items, including claimer details when claimed. |
| `GET` | `/api/lost-items/mine/{id}` | Required | Get one item reported by the current user. |
| `PUT` | `/api/lost-items` | Required | Update an item using the JSON body below. |
| `DELETE` | `/api/lost-items/{id}` | Reporter identity required | Delete an item reported by the current user. |

### Statuses

| Method | Endpoint | Authentication | Description |
|---|---|---|---|
| `GET` | `/api/status` | Public | Return available statuses (`id`, `displayName`). |

