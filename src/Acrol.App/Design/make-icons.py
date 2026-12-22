# Writes Design/Icons.axaml from the SVG files of Fluent UI System Icons. Usage: python -I make-icons.py <svg folder> <output file>
import re, sys, os
src, out = sys.argv[1], sys.argv[2]
ICONS = [  # name in the app, file
 ("FlipSideways","flip_horizontal_20_regular"),("FlipUpsideDown","flip_vertical_20_regular"),("TurnRight","arrow_rotate_clockwise_20_regular"),
 ("TurnLeft","arrow_rotate_counterclockwise_20_regular"),("Reset","arrow_reset_20_regular"),("Cut","cut_20_regular"),("Save","save_20_regular"),("SaveEdit","save_edit_20_regular"),("SaveSync","save_sync_20_regular"),("Search","search_20_regular"),("SortUp","arrow_sort_up_20_regular"),("SortDown","arrow_sort_down_20_regular"),("Add","add_20_regular"),("Subtract","subtract_20_regular"),("Play","play_20_filled"),("Stop","stop_20_filled"),("Remove","delete_20_regular"),("Edit","edit_20_regular"),
 ("Back","arrow_left_20_regular"),("Forward","arrow_right_20_regular"),("ChevronRight","chevron_right_20_regular"),("ChevronDown","chevron_down_20_regular"),("ChevronUp","chevron_up_20_regular"),
 ("Folder","folder_20_regular"),("FolderOpen","folder_open_20_regular"),("FolderAdd","folder_add_20_regular"),("File","document_20_regular"),("FileAdd","document_add_20_regular"),
 ("OpenOutside","open_20_regular"),("Settings","settings_20_regular"),("Stations","live_20_regular"),("Setup","task_list_ltr_20_regular"),
 ("Warning","warning_20_filled"),("Error","error_circle_20_filled"),("Info","info_20_filled"),("Good","checkmark_circle_20_filled"),("InfoOutline","info_20_regular"),
 ("Check","checkmark_20_regular"),("Close","dismiss_20_regular"),("More","more_horizontal_20_regular"),("Circle","circle_20_regular"),
 ("Picture","image_20_regular"),("Song","music_note_2_20_regular"),("Host","mic_20_regular"),("Advert","megaphone_20_regular"),("Jingle","sound_wave_circle_20_regular"),
 ("Identity","tag_20_regular"),("Options","options_20_regular"),("Shield","shield_20_filled"),("Volume","speaker_2_20_regular"),
 ("Restore","arrow_counterclockwise_20_regular"),("Refresh","arrow_clockwise_20_regular"),("Update","arrow_sync_20_regular"),("Undo","arrow_undo_20_regular"),
 ("Copy","copy_20_regular"),("Draft","drafts_20_regular"),("Game","games_20_regular"),("Link","link_20_regular"),("Help","question_circle_20_regular"),
 ("Drop","arrow_download_20_regular"),("Theme","dark_theme_20_regular"),("Build","box_20_regular"),("Lock","lock_closed_20_regular"),("Share","share_20_regular"),
]
lines = ['<ResourceDictionary xmlns="https://github.com/avaloniaui" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">',
 '  <!-- Icons, named by what they mean in ACROL. Drawn by Microsoft: Fluent UI System Icons, MIT licence (see THIRD_PARTY_NOTICES.md).',
 '       Each is 20 by 20. Made by Design/make-icons.py: change the list there, not this file. -->']
for name, file in ICONS:
    svg = open(os.path.join(src, f"ic_fluent_{file}.svg"), encoding="utf-8").read()
    assert 'viewBox="0 0 20 20"' in svg, file
    paths = re.findall(r'<path\b[^>]*\bd="([^"]+)"', svg)
    assert paths and not re.search(r'<(circle|rect|g|ellipse|polygon)\b', svg), file
    lines.append(f'  <StreamGeometry x:Key="Icon.{name}">F1 {" ".join(paths)}</StreamGeometry>')
lines.append('</ResourceDictionary>')
open(out, "w", encoding="utf-8", newline="\n").write("\n".join(lines) + "\n")
print(len(ICONS), "icons")
