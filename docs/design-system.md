# The design system of the ACROL app

How the app looks and speaks, in one place. A page is built from these parts and nothing else, so that every page works the same way and a change here reaches all of them.

See it drawn: start the app with `--gallery`, or look at `src/Acrol.App/Views/GalleryView.axaml`. The gallery shows every part in every state and is the reference when this text and the app disagree.

## What it is for

In this order:

1. **Clear.** Someone who has never seen the app knows where they are, what the page is about, and what to do next.
2. **Short.** A word and an icon rather than a sentence. One line of help at most.
3. **Calm.** One main action per screen. Colour means something or is absent.
4. **Recognisable.** Only after the three above.

## Where things are

```
src/Acrol.App/Design/
  Tokens.axaml      every colour and size, by name
  Icons.axaml       every icon, by meaning (made by make-icons.py)
  Styles.axaml      looks that are a class on an ordinary control
  Controls/         the parts that are more than a class
  Ui.cs             Ui.Icon and Ui.Hint for buttons
```

It sits on Avalonia's Fluent theme, whose own controls (text box, list, tick box, slider) are used as they are and take their colours from `Tokens.axaml`.

## Tokens

Views never name a colour, a font size or a corner of their own. A test (`DesignTests`) fails when one does.

**Surfaces**, from back to front: `Surface.Window`, `Surface.Rail` (the side bar), `Surface.Card`. `Surface.Hover`, `Surface.Pressed` and `Surface.Selected` lie over any of them. `Surface.Veil` dims the window behind a dialog. `Surface.Inverse` is for what passes over the page (toast, tooltip).

**Text**: `Text.Primary`, `Text.Muted` (details), `Text.Disabled`.

**Lines**: `Line.Soft` divides. `Line.Control` is the edge of something you can type in.

**Accent** (`Accent`, `Accent.Hover`, `Accent.Pressed`, `Accent.Back`, `Accent.Text`, `Text.OnAccent`): the main action of a screen, what is selected, and "something for you to do". Nothing else.

The accent is not one fixed colour. It is the accent colour of Windows, unless the player chose another in Settings; violet when Windows has none to give. `Design/Accents.cs` takes that one colour and works out every shade above for both themes: it keeps the hue and looks for the lightness at which each shade can be read on what is behind it. So a page never has to care which colour it is, and never names one. `Tokens.axaml` holds the shades of violet, which is what the app looks like until an accent is asked for; `AccentTests` keeps those lines equal to what `Accents.cs` makes, and checks the contrast of every pair for colours all around the wheel, yellow, grey, white and black included.

**Status**, each with `.Back`, `.Text` and `.Icon`:

| Tone | Means | Example |
|---|---|---|
| `Good` | Done, nothing to do | In the game |
| `Info` (the accent) | Something for you to do | To update |
| `Warn` | Will go wrong, or needs care | To remove; Story Mode only |
| `Bad` | Went wrong, cannot be used | Unusable |
| `Neutral` | Just a fact | Draft |

A status is always an icon and a word. Never colour alone.

**Type**, on the font of Windows. Six sizes, by class on a `TextBlock`:

| Class | Size | For |
|---|---|---|
| `display` | 28 | The gallery's own title. Rare |
| `title` | 20 | The name of a page |
| `subtitle` | 16 | The name of a part of a page |
| (none) | 14 | Names and what you typed |
| `muted` | 13 | Details next to a name |
| `caption` | 12 | Hints |

`strong` makes the name of a row semibold. `num` lines numbers up in columns. `heading` is the small title of a table column.

**Space**: 4, 8, 12, 16, 24, 32, 48 and nothing in between. 4 inside a group, 8 between related things, 12 or 16 between groups, 24 between parts of a page.

**Sizes**: controls are 32 high (28 for `small`), icons 16 (20 for `large`). Corners: 4 on controls, 8 on cards, 12 on dialogs.

## Icons

`Icon.Add`, `Icon.Play`, `Icon.Remove`, `Icon.Back`… named by what they mean in ACROL, not by what they show, so that one meaning always has one icon. They are Microsoft's Fluent UI System Icons (MIT). To add one: put its name in the list in `make-icons.py` and run it.

One icon, one meaning: `Icon.Remove` is never used for "close", `Icon.Update` only for the game.

## Parts

### Button

| Class | For | How many |
|---|---|---|
| `primary` | The main action of the screen | One in view |
| (none) | Something you can do here | A few |
| `subtle` | A lesser action | |
| `icon` | An action that repeats in every row, or is known by its icon | |
| `danger` | Removes or takes out. With `primary`: the confirming button of such a question | |
| `link` | Opens something outside the app | |
| `nav` (+ `here`) | A destination in the side bar | |
| `row` | A whole row that opens what it shows | |

A `ToggleButton` is a button that stays in, for something that is on or off, such as "mirrored" or "same width and height". It takes the same classes, and is tinted with the accent while it is on. For a setting with a sentence to it, use a tick box.

`d:Ui.Icon` puts an icon in front of the text. A button of class `icon` must have `d:Ui.Hint`: one or two words that become its tooltip and its name for screen readers. A test checks this.

### NavItem and SectionItem

Two different things that must look different:

- **`Button.nav`**: a destination of the app, in the side bar, on the rail's surface, with a bar at its left when you are there.
- **`SectionItem`**: one part of the thing you are editing, inside the page, with a count and a tick (`Mark="Done"`) or a warning (`Mark="Problem"`), tinted with the accent when it is the one shown.

### PageHeader

The top of every page. `Title` is where you are. On a page that was opened from another, `Trail` names that page and the header shows a back arrow and `Trail > Title`; both go back (`BackCommand`). `Aside` is a small mark right after the title, such as a `SaveMark`, and `Note` a quiet line for what a mark cannot say, such as why something could not be saved. The page's own actions are its content, at the right, main action last.

### Field

A label above, the control as content, and below it a `Hint` or, in its place, an `Error`.

- `IsRequired` shows the word **Required** next to the label, in the accent. The word, not a star: nobody has to know what a star means, and a screen reader says "Name, required". What is optional is not marked; its help says so.
- `Help` adds a small **?** after the label. Pointing at it, or pressing it with the mouse or the keyboard, shows one or two sentences: what the field is for, and the form it expects if it expects one. Help is for what you may want to know once; what you must know every time is a `Hint`.

`HelpTip` is that **?** on its own, for what is not a `Field`: a tick box, the heading of a column, the title of a card. Give it `Text`, and `About` (what it explains), which a screen reader reads as "About the volume".

A text box of class `inline` is for table cells: it looks like text until you point at it or type in it.

### Badge

A state in one word with its icon: `<d:Badge Tone="Good" Text="In the game" />`. One per row.

### InfoBar

One thing to know on this page, in one line, with at most two buttons as its content. `Tone` as above; `CanClose` adds a cross. If it needs two sentences, it is not an InfoBar: shorten it, or it belongs in a dialog.

### Rows, cards, empty lists, drop zones

- `Border.card`: a part of a page with its own surface.
- `Border.row`: a line of a list or table; `Button.row` when the whole row opens something.
- `EmptyState`: what a list shows while it has nothing. A title, one line saying what belongs here, and the button that starts it.
- `DropZone`: where files can be dropped. `IsActive` while something is dragged over the window.
- `Border.wheel`: a station's icon as on the game's radio wheel, round on black in both themes. `Border.picture`: any other picture.
- `Border.stepper`: a number with a minus at its left and a plus at its right, in one outline so that the three read as one control. The number is a button of classes `subtle small tight` that opens a slider for large changes, and takes `changed` when it is not the default. The volume of a sound is one.

### SaveMark

Whether what is on the screen is saved, as a floppy disk next to its name: `<d:SaveMark State="Unsaved" Hint="Not saved" />`.

| `State` | Shape | Colour |
|---|---|---|
| `Saved` | a floppy disk | green |
| `Unsaved` | a floppy disk with a pen | amber |
| `Saving` | a floppy disk with two arrows | grey |
| `Failed` | a floppy disk | red, and the reason in words next to it |
| `None` | nothing | |

The shape changes with the colour, so that the colour is never all that tells. `Hint` is the same in words: it shows when the mark is pointed at, and it is what a screen reader says.

### A table

A list whose rows have the same parts in the same places, such as the sounds of a station.

- **Columns** are written once, as text in a resource (`<x:String x:Key="Columns.Sounds">32,3*,2*,72,116,32,32</x:String>`), and given to the grid of the headings and to the grid of every row with `d:Ui.Columns="{StaticResource Columns.Sounds}"`. A heading then cannot end up beside its column when a row gains a part.
- **Headings** are a `Border.row` above the list. A column that can be sorted has a `SortHeader`; one that cannot has a `TextBlock.heading`.
- **`SortHeader`**: `Text`, a `Command` that the table sorts on, and `Direction` (`None`, `Up`, `Down`), which the table sets back and which shows as an arrow. One column is sorted at a time. A click goes from A to Z to Z to A and back to the table's own order. `UpText` and `DownText` say what the two mean where it is not the alphabet ("shortest first"); a screen reader hears "Length, sorted shortest first".
- **Rows** are a `Border.row` each. Text that is typed in place is a `TextBox.inline`, whose text starts 8 from the edge of its column like a heading's.
- **Searching** is a text box above the headings, with `Icon.Search` in front, a cross to empty it, and the count next to it: "240 songs", or "3 of 240". Ctrl+F goes to it and Esc empties it. When nothing matches, an `EmptyState` says so and offers to clear the search.
- **Long lists**: give the `ItemsControl` a `VirtualizingStackPanel` as its panel, so that rows exist only where they are in view. What a row can open (the trim panel) is made when it opens, not with the row. `d:Ui.StartOver` on the `ScrollViewer`, bound to something that changes with the search and the order, starts at the top again.
- Sorting and searching are for the eye: they change what is shown, never the order of what is saved.

### StepBox

A value that is typed, with a step at each side: a time, a length in seconds. It looks like the stepper above, with a text box in the middle.

- `Text` is what it shows. What is typed is not bound back: on Enter, or when the keyboard leaves the box, it goes to `CommitCommand`, which takes it or not. Then the box shows `Text` again, so something that is not a value simply goes back to what it was. Esc gives up the typing.
- `LessCommand` and `MoreCommand` are the two buttons, with `LessHint` and `MoreHint` as their names: say the step, "0.1 s earlier", not "less".
- `Label` is its name for a screen reader. Put it in a `Field` for the label people see.

### Timeline

A sound drawn along its length, to choose the part of it that plays.

- `Peaks` (the highest level of each hundredth of a second, from 0 to 1) and `Length` in seconds are the sound. `Timeline.Sample` is a made-up one, for the gallery.
- `Start` and `End` are the two handles at the sides, each a line with a grip in its middle, bound both ways. What is outside them is drawn in grey. They keep half a second between them.
- `FadeIn` and `FadeOut`, in seconds, bound both ways, show as slopes, and the drawing gets lower with them. Each has a handle of its own: a small corner at the top, where the fade meets the full sound. With no fade it sits in the corner of the part that plays, to be pulled out of it. A fade ends where the other begins.
- Pointing at a handle names it: Start, End, Fade in, Fade out.
- `ViewStart` and `ViewEnd` choose the stretch that is shown: all of it, or a few seconds, where a drag is finer.
- `Position` draws a line where the sound plays; not a number when it does not play.
- `SeekCommand` gets the time of a click between the handles.

The handles are for the mouse. Give every Timeline the same four values as `StepBox`es next to it, as the editor does: that is how the keyboard and a screen reader set them, and how anyone sets them exactly.

`d:Ui.Reveal`, on any control, scrolls it into view when it turns true: for a part that opens under what was clicked, as this one does. It acts only on what holds the keyboard, which is what was just clicked, so that a row of a long list is not pulled into view when it is merely drawn again.

### Dialog and toast

- **Dialog** (`Border.dialog` over `Border.veil`): only for a decision that cannot be undone, for waiting, and for a result that must be read. The title is the question ("Remove Night Drive FM?"), the text one sentence of consequence, the buttons say what they do ("Remove", "Cancel"), the confirming one at the right.
- A question with two things to do and a way out (`Dialog.Choose`) has a third button between the two: "Save the changes to Night Drive FM?" with **Cancel**, **Don't save**, **Save**. Esc is the way out.
- **Toast** (`Border.toast`): what just happened, with **Undo** when it can be undone. Prefer a toast with Undo to a question. It leaves by itself after 8 seconds, and when the page is left.
- In a dialog, what must be known is an `InfoBar` (Story Mode), what is good to know a quiet line with an icon (the question from Windows), and a long list is folded behind **Show** with its count as the title ("3 files will be written").

### A page

Every page is the same three things, top to bottom:

1. `PageHeader`: where you are, and the page's own actions at the right.
2. The content, which scrolls.
3. `Border.bar`, on pages where something comes next: at the left what stands now or what to do next, at the right the one `primary` button. The next step is always in this place: **Next: add a song**, then **Build station**, then **Update game**.

A page that is opened from another (a station from the list) shows the trail in its header and is not in the side bar. The side bar holds destinations only, never the parts of one thing: those are `SectionItem`s inside the page.

## Words

1. **One name per thing**, everywhere:

   | Word | Is |
   |---|---|
   | Station | What plays on the radio. Never "pack" or "radio" |
   | Draft | A station that was never built |
   | Build | Make the station from its sounds |
   | Update game | Put what changed into the game |
   | Remove | Take away, to the Recycle Bin |
   | Restore | Put back as it was |
   | Setup | What the game needs, once |
   | Identity, Songs, Host clips, Jingles, Adverts, Options | The parts of a station, always in this order |
   | In the game | The station is on the radio as it is here |
   | To add, To update, To remove | What **Update game** will do with it |
   | Unusable | A file that cannot be read |
   | Edited | The player changed a station that someone else made |
   | Next | The one thing to do now, in the bar at the bottom of a station |

   Not used: "pack", "project", "station maker", "sync", "install". The file is "a station file" or `.radiopack`.

2. **Buttons**: one or two words, a verb first ("Add songs", "Update game"). The same action has the same name before, during and after: **Remove** asks "Remove …?" and reports "… removed".
3. **Help**: one short line at most, without "please" and without explaining the obvious. Longer explanations go behind a link to the guide.
4. **Problems** say what is wrong and what to do, in that order: "The game is running. Close it, then try again."
5. **Safety facts are shortened, never dropped**: Story Mode only; game files are not touched; what will be written, before it is.
6. Sentence case. No exclamation marks. Numbers as digits.

## For everyone

Checked by tests where a test can check it:

- Text has a contrast of at least 4.5 to 1 with what is behind it, icons and edges 3 to 1, in both themes (`DesignTests`, over the pairs that are used).
- Everything can be reached and used with the keyboard. Tab follows the order of reading, which is the order things are written in: write a page top to bottom and left to right, with a `Grid`, not with a `DockPanel` that names the bottom first (`WindowTests` walks every page with Tab).
- The keyboard's place shows as a ring of two lines (`Focus.Outer`, `Focus.Inner`), one of which shows on any colour. It appears after Tab or an arrow key, not after a click.
- Enter confirms a dialog, Esc cancels it, Alt+Left goes back. An open dialog keeps the keyboard to itself.
- Every icon-only button has a name.
- Nothing is told by colour alone.
- Things to click are at least 28 by 28, 32 where there is room.
- Pages hold at the smallest window, 820 by 460.

## Changing it

- A new colour or size: add a token, for both themes, and a line here. Add its pairs to the contrast test.
- A new part: build it in `Design/`, show every state in the gallery, describe it here.
- A page needs something the system lacks: extend the system. Do not make an exception in the page.
