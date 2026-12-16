import { HttpContextToken } from '@angular/common/http';
// Public autocomplete needs no session and must not trigger account lookups.
export const PUBLIC_API_REQUEST = new HttpContextToken<boolean>(() => false);
