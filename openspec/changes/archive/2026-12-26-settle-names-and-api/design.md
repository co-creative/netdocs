# Design

- **Old names fail, they aren't accepted.** `marginsCm` and `margins` have a different order; accepting both would leave two
  ways to write a page for good. The error names the new key.
- **Fixes.** A renamed name is a suggestion with one candidate, which is a safe fix already. The fix for `marginsCm` also
  reorders the values on its line. A brand file isn't edited (`template fix` works on the template); its error names the key.
- **Lengths are centimetres everywhere**, except font sizes (points). The docs say so once; no key carries a unit.
- **Directive text properties** are parsed by the code that parses a style, and laid over the element's style. The checks of a
  style's values, fonts, PDF/A embedding and hyphenation language run on them too.
- `spaceBefore`, `spaceAfter` on a paragraph at a fixed position have no meaning and fail, as `keepTogether` does.
- **Caption on `:::image`**: only in the flow. A positioned image has no caption, because nothing says where it would go.
- **Internal constructors** instead of `required` properties: adding a property is then never a breaking change. The types stay
  records (value equality, `with`).
- `theme.hyphenate` and `page.footnotes` stay where they are.
