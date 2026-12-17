# Users and branches admin

## What it does
An **Admin** manages the people and places that use the POS: creates **branches** (name, label code, address, phone, emails, and the services it offers with a price list each), creates **users** (name, optional phone and email, role, branch and a 4-digit PIN), finds them by name, phone or email, gives a new PIN to someone who forgot theirs, unlocks a locked user, and deactivates people who leave. Each **terminal** chooses which branch it works for on the login screen, and the browser remembers it.

Until this feature, users and branches only existed in the development sample data.

## Rules

**Who** (`BranchService`, `UserService`)
1. Only an **active Admin** manages branches and users. Managers, Cashiers and Marketing cannot. The role is read from the database.
2. Every change is audited: `BRANCH_CREATED`, `BRANCH_UPDATED`, `BRANCH_SERVICES_CHANGED`, `BRANCH_DEACTIVATED`, `BRANCH_REACTIVATED`, `USER_CREATED`, `USER_UPDATED`, `USER_PIN_RESET`, `USER_UNLOCKED`, `USER_DEACTIVATED`, `USER_REACTIVATED`. **PINs never appear in the audit log.**

**Branches**
3. A branch has a name (2–60 characters, unique, case-insensitive) and a **code** (2–10 capital letters, digits or "-", unique; typed lowercase it is stored uppercase).
4. The **code never changes**: it is printed on every garment label (`CEN-20261127-000042-03`).
5. A branch chooses its **services** (from Servicios), each with the **price list** it sells from, e.g. Tintorería → Lista AA ([ADR 0020](../decisions/0020-price-list-per-branch-service.md)). A new branch has none and sells nothing until it gets them. Admin sets them in the Sucursales pop-up, in the same step as the branch's data. Mercadotecnia has no screen for it since Precios lost its Sucursales section ([2026-12-17](../specs/2026-12-17-promise-laundry-menu.md)); the rule in `SetBranchServicesAsync` still allows both roles ([ADR 0017](../decisions/0017-admin-and-marketing-edit-the-catalog.md)).
6. The Admin can change the name, **Dirección** (up to 200 characters), **Teléfono** (a Mexican number of **10 digits**, written and stored like the guests' phone: the field stops at 10 digits, a pasted `+52` number becomes its 10 digits, and it is shown as "55 1234 5678"), **Correo de la sucursal** (stored lower case) and the **alert emails** (up to 5, separated by ";" or ","). An empty optional field clears it.
7. A branch can be deactivated only **without active users** (move or deactivate them first) and **without an open shift** (close the drawer first). It can be reactivated.

**Users**
8. A user has a name (2–60 characters), a role (Cajero, Gerente, Administrador, Mercadotecnia), an **active** branch and a **4-digit PIN**, stored only as a hash ([pin-login](pin-login.md), rule 9). **Teléfono** and **Correo** are optional and follow the branch rules (rule 6, `ContactRules`). A user belongs to **one** branch (developer's decision, 2026-12-17).
9. Two **active** users of the same branch cannot have the same name (case-insensitive): the login screen lists names. Other branches, or inactive users, may share it.
10. **New PIN**: replaces the PIN and also unlocks the user.
11. **Unlock**: lifts the 5-minute lock after 3 wrong PINs right away.
12. **Deactivate**: the user disappears from the login screen and cannot log in. **Reactivate** is refused if another active user of the branch now has the name, or if the branch is inactive.
13. An Admin **cannot change their own role or deactivate themselves**. Since only Admins make these changes, there is always at least one active Admin.

**Terminal branch** (`LoginService.GetBranchesAsync`, `TerminalBranchStore`)
14. With more than one active branch, the login screen asks **"¿En qué sucursal está esta caja?"** and the browser remembers the answer (`localStorage`). With one branch it never asks.
15. **Cambiar sucursal** picks another one. If the remembered branch was deactivated, the screen asks again.
16. The terminal's branch only decides **which names are listed**. Every user still needs their own PIN, and everything they do happens in **their own** branch (`User.BranchId`).

**Usuarios screen** (`UserService.Matches`)
17. Users are shown **by branch**: a card per branch (active first, by name) that opens to its users; the Admin's own branch starts open. **Buscar** finds a user by **name or email** (ignoring case and accents: "magallan" finds "Magallán") or by **phone digits** (ignoring spaces and dashes: "5598" finds "55 9837 8810"). While searching, only branches with a match are shown, already open. **Sucursal** and **Mostrar inactivos** narrow the list further.

## Edge cases
- **Two Admins create the same name at the same instant:** both could succeed; the uniqueness check is in the service, not in the database. Acceptable for now; the Admin can rename one.
- **An Admin edits their own name:** the header keeps the old name until they log in again.
- **Moving a user to another branch** while they are logged in: their session keeps the old branch until they log in again.
- **Browser data cleared:** the terminal asks for its branch again.

## Code
- Rules: [`BranchService`](../../src/SevenPos.Core/Organization/BranchService.cs), [`UserService`](../../src/SevenPos.Core/Organization/UserService.cs), [`ContactRules`](../../src/SevenPos.Core/Organization/ContactRules.cs), [`AdminGuard`](../../src/SevenPos.Core/Organization/AdminGuard.cs), [`LoginService`](../../src/SevenPos.Core/Organization/LoginService.cs)
- Tests: [`BranchServiceTests`](../../tests/SevenPos.Core.Tests/BranchServiceTests.cs), [`UserServiceTests`](../../tests/SevenPos.Core.Tests/UserServiceTests.cs), [`LoginServiceTests`](../../tests/SevenPos.Core.Tests/LoginServiceTests.cs)
- Screens: [`UserAdmin.razor`](../../src/SevenPos.UI/Organization/UserAdmin.razor) (`/admin/users`, "Usuarios": cards Total, Activos and Administradores, the filters, and a card per branch with a table of Nombre, Contacto, Rol, Estado and Acciones), [`BranchAdmin.razor`](../../src/SevenPos.UI/Organization/BranchAdmin.razor) (`/admin/branches`, "Sucursales": cards Total and Activas, a table with ID, Nombre with phone and email, Dirección, Servicios as "Tintorería → Lista AA", Usuarios, Estado, and a pop-up with the data and the services together), [`BranchServicesEditor`](../../src/SevenPos.UI/Organization/BranchServicesEditor.razor) (a service per row: tick and list; Elegir todos, Quitar todos), [`PinFields`](../../src/SevenPos.UI/Organization/PinFields.razor), [`PinLogin.razor`](../../src/SevenPos.UI/Login/PinLogin.razor), [`TerminalBranchStore`](../../src/SevenPos.UI/Login/TerminalBranchStore.cs)

## Not built yet
- **Device registration** (DISPOSITIVOS in ER rev. 2): a terminal bound to its branch by the server instead of the browser.
- A user who works in **several branches**.
- Managers managing the staff of their own branch.
- Automatic logout after inactivity (open question in [pin-login](pin-login.md)).

## Open questions (for the client)
1. Can a **Gerente** create users or reset PINs for **their own branch**, or only the Admin? Today only the Admin.
2. Does anyone work in **more than one branch** (a relief cashier)? Today a user belongs to one branch.
3. Should a PIN avoid easy ones (`0000`, `1234`)?
