# Design

How 7Pos looks, and where each decision lives. The redesign goes by parts, each its own branch from `dev` (see CLAUDE.md): **side menu + tokens** (done), then shared components, then one screen at a time.

## Sources
- **Brand:** 7Clean's colors and fonts, read from the stylesheet of [7clean.mx](https://www.7clean.mx) (2026-12-10). The white logo is the site's footer logo (`wwwroot/brand/7clean-white.png`).
- **Layout:** the "Vendorin – POS Dashboard UI Kit" from the Figma Community, shared as screenshots: a full-width top bar, a light side menu with icons and section titles, white cards on a light grey page. We follow its layout only; no asset of the kit is copied.

## Tokens (`src/SevenPos.UI/wwwroot/tokens.css`)
Every color, size, radius, shadow and duration is a CSS variable. Components use the variables, never raw hex values (older pages still have raw values; they move over in the components branch).

| Token | Value | Use |
|---|---|---|
| `--color-primary` | #1874A7 (7Clean blue) | top bar, links, primary buttons |
| `--color-primary-strong` | #135F89 | text on the light-blue highlight |
| `--color-accent` | #98BF2E (7Clean green) | the active item's edge, avatar, accents. **Never text**: 2.1:1 on white |
| `--color-success / warning / danger` | darker green, orange, red | text and icons that carry a state; each has a `-soft` background |
| `--color-text` / `--color-text-muted` | #18212C / #586474 | body text / secondary text (6:1 on white) |
| `--color-text-subtle` | #7A8594 | only non-text: icons beside a label, placeholders |
| `--font-sans` | Inter | everything |
| `--font-brand` | Bebas Neue | brand touches only: "POS" next to the logo, the section name in the top bar |

Every text color pair was checked to be at least 4.5:1 (WCAG AA).

## Fonts and icons
- **Inter** (variable) and **Bebas Neue**, both SIL Open Font License, served from `wwwroot/fonts` (no Google Fonts request). Licenses are next to the files.
- **Lucide** icons (ISC license), outline, 2px stroke. `Shared/Icons.cs` holds the ones we use; `<Icon Name="cart" />` draws one. To add an icon, copy the shapes inside its `<svg>` from the `lucide-static` package into `Icons.cs`.
- An icon next to visible text is decorative (hidden from screen readers). An icon alone needs `Label`.

## Rules
1. One primary color (blue) for actions; green is an accent, not a text color.
2. Click targets are at least 44px high (menu items, top bar buttons).
3. Keyboard: every control shows a focus ring (`:focus-visible`), and "Saltar al contenido" jumps over the menu.
4. Motion is short (120–200ms) and turns off with the system's "reduce motion" setting.
5. Amounts use tabular numbers, so they line up in columns.
6. Screens from 1024px wide show the side menu; smaller screens open it as a drawer from the top bar.

## Checking a page
`tools/ui-screenshots.ps1` takes desktop and phone screenshots of any pages with headless Chrome (instructions at the top of the file). Use it before asking for the manual check.

## Credits
- Brand assets: 7Clean.
- Layout reference: Vendorin – POS Dashboard UI Kit (Figma Community).
- Inter by Rasmus Andersson, Bebas Neue by Dharma Type (OFL 1.1); Lucide icons (ISC).
