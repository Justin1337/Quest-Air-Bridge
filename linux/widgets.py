"""Small GTK building blocks. The two illustrations use the same geometry."""
import gi
gi.require_version("Gtk", "3.0")
from gi.repository import GdkPixbuf, Gtk


def box(vertical=False, space=0, style=None):
    child = Gtk.Box(orientation=Gtk.Orientation.VERTICAL if vertical else Gtk.Orientation.HORIZONTAL,
                    spacing=space)
    if style:
        child.get_style_context().add_class(style)
    return child


def pack(parent, child, expand=False):
    parent.pack_start(child, expand, True, 0)
    return child


def label(text="", style="", wrap=False):
    child = Gtk.Label(label=text, xalign=0, yalign=.5)
    if wrap:
        child.set_line_wrap(True)
        child.set_max_width_chars(24)
        child.set_hexpand(True)
        child.set_line_wrap_mode(2)
    for name in style.split():
        child.get_style_context().add_class(name)
    return child


def button(text, callback, style="", tooltip=None):
    child = Gtk.Button.new_with_label(text)
    for name in style.split():
        child.get_style_context().add_class(name)
    child.set_focus_on_click(False)
    child.connect("clicked", lambda *_: callback())
    if tooltip:
        child.set_tooltip_text(tooltip)
        child.get_accessible().set_name(tooltip)
    return child


def equal_pair(space):
    row = box(space=space)
    row.set_homogeneous(True)
    return row


def wifi_graphic(enabled):
    colour = "#36dfbd" if enabled else "#ff6d79"
    svg = f'''<svg xmlns="http://www.w3.org/2000/svg" width="230" height="54" viewBox="0 0 230 54">
    <g fill="none" stroke="#b3d2e0" stroke-width="2.5" stroke-linecap="round" stroke-linejoin="round">
      <rect x="3" y="7" width="56" height="33" rx="4"/>
      <path d="M4 32H58M31 40V47M20 47H42"/>
      <path d="M157 39L160 20Q162 6 177 6H200Q216 6 218 20L221 39Q221 44 214 44H205C199 44 196 36 189 36S178 44 172 44H164Q157 44 157 39Z"/>
      <path d="M162 15H216M169 23V29M189 23V29M209 23V29"/>
      <path stroke="#527b91" stroke-dasharray="1 6" d="M69 27H86M134 27H151"/>
      <path stroke="{colour}" stroke-width="3" d="M92 21Q109 6 126 21M98 28Q109 17 120 28M104 35Q109 30 114 35"/>
      <circle cx="109" cy="41" r="2" fill="{colour}" stroke="none"/>
    </g></svg>'''
    return svg_pixbuf(svg)


def svg_pixbuf(svg):
    """Render only our own local illustrations, without a Cairo Python binding."""
    loader = GdkPixbuf.PixbufLoader.new_with_type("svg")
    loader.write(svg.encode())
    loader.close()
    return loader.get_pixbuf()
