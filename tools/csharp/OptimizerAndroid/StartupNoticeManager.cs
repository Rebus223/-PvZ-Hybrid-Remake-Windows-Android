using System;
using Godot;

namespace PvZ_034_Optimizer;

public static class StartupNoticeManager
{
	private static bool _shown;

	public static readonly string ChangelogBbCode = "[center][font_size=30][color=#CC0000]!!!ВАЖНО!!![/color][/font_size][/center]\r\n[center][font_size=19]Единственный официальный источник перевода - Telegram-канал\r\n[url=https://t.me/ModsForPvZ][color=#0da6ff]@ModsForPvZ[/color][/url]\r\nСкачивая игру из неофициальных источников, вы рискуете наткнуться на вредоносное ПО или устаревший перевод![/font_size][/center]\r\n\r\n[center][font_size=28][color=#FFD95A]PvZ Hybrid Remake v. 0.34 RU[/color][/font_size][/center]\r\n\r\n[font_size=19][color=#FFD95A]Авторы перевода:[/color]\r\nKeiros06 - Автор текста и автор проекта\r\nRebus - Главный художник и PR менеджер\r\nalicest - Помощник по визуалу\r\n\r\n[color=#FFD95A]Изменения версии 0.34[/color]\r\n\r\n* [color=#90ee90]Новые растения и гибриды:[/color]\r\n  - [color=#f8df9a]Кабачковый Гриб Судьбы[/color]: при пробуждении или обмане вызывает ещё более мощный взрыв судьбы.\r\n  - [color=#f8df9a]Вишнёвая бомба-колючка[/color]: сажается без почвы и разбрасывает при взрыве шипастые шары по технике.\r\n  - [color=#f8df9a]Гипногриб-танцор[/color]: призывает гипногрибы и заставляет съевших зомби призывать двойников.\r\n  - [color=#f8df9a]Психоделическая катапульта[/color]: таинственный гриб с тройной личностью.\r\n  - [color=#f8df9a]Ореховая Карамбола[/color], [color=#f8df9a]Кола-горохострел[/color], [color=#f8df9a]Сонный горохострел[/color], [color=#f8df9a]Перековщик колёс[/color], [color=#f8df9a]Кактусовый высокий орех[/color], [color=#f8df9a]Тыквенная коробка[/color], [color=#f8df9a]Звёздная коробка[/color], [color=#f8df9a]Огненная арбузопульта[/color], [color=#f8df9a]Трусливый Гриб Судьбы[/color].\r\n\r\n* [color=#ffb8b8]Новые зомби и испытания:[/color]\r\n  - [color=#f8df9a]Штурмовой футбольный Зомбони[/color], [color=#f8df9a]Зомбони со стальными шипами[/color], [color=#f8df9a]Дикая газонокосилка[/color].\r\n  - Новые уровни, испытания и система модов версии 0.34.\r\n\r\n* [color=#74b9ff]Локализация и оптимизация 0.34 RU (Android):[/color]\r\n  - [color=#f8df9a]Полный русский перевод контента 0.34[/color]: Альманах, меню, настройки, описания уровней, управление модами и диалоги.\r\n  - Ускоренный запуск ресурсов (в 4-6 раз быстрее), исправленная вёрстка, мобильные UI-текстуры и адаптация под 0.34.[/font_size]";

	public static void TryShowStartupNotice(MainMenu mainMenu)
	{
		if (_shown || mainMenu == null || !GodotObject.IsInstanceValid(mainMenu) || mainMenu.wait)
		{
			return;
		}
		try
		{
			if (GameSaveManager.Instance != null && DialogManager.Instance != null && !DialogManager.Instance.HasOpenDialogs && !string.IsNullOrEmpty(GameSaveManager.Instance.GetUserCurrent()) && DialogManager.Instance.DialogCreate("DialogBoxTips") is DialogBoxTips dialogBoxTips && GodotObject.IsInstanceValid(dialogBoxTips))
			{
				_shown = true;
				dialogBoxTips.text = ChangelogBbCode;
				ConfigureTipsDialog(dialogBoxTips);
			}
		}
		catch (Exception ex)
		{
			try
			{
				GD.PrintErr("[StartupNoticeManager] Failed to show startup notice: " + ex.Message);
			}
			catch
			{
			}
		}
	}

	private sealed class NoticeHandlers
	{
		private readonly RichTextLabel _textLabel;

		public NoticeHandlers(RichTextLabel textLabel)
		{
			_textLabel = textLabel;
		}

		public void OnMetaClicked(Variant meta)
		{
			try
			{
				string text = meta.AsString();
				if (!string.IsNullOrEmpty(text))
				{
					OS.ShellOpen(text);
				}
			}
			catch
			{
			}
		}

		public void OnGuiInput(InputEvent ev)
		{
			if (ev is InputEventMouseButton { Pressed: not false } inputEventMouseButton)
			{
				VScrollBar vScrollBar = _textLabel.GetVScrollBar();
				if (vScrollBar != null)
				{
					if (inputEventMouseButton.ButtonIndex == MouseButton.WheelUp)
					{
						vScrollBar.Value = Math.Max(vScrollBar.MinValue, vScrollBar.Value - 45.0);
					}
					else if (inputEventMouseButton.ButtonIndex == MouseButton.WheelDown)
					{
						vScrollBar.Value = Math.Min(vScrollBar.MaxValue, vScrollBar.Value + 45.0);
					}
				}
			}
		}
	}

	private static void ConfigureTipsDialog(DialogBoxTips dialog)
	{
		try
		{
			FontFile fontFile = null;
			try
			{
				fontFile = GD.Load<FontFile>("res://Asset/Font/fzkt.ttf");
			}
			catch
			{
			}
			if (fontFile == null)
			{
				try
				{
					fontFile = GD.Load<FontFile>("res://Asset/Font/Russian.ttf");
				}
				catch
				{
				}
			}
			Control nodeOrNull = dialog.GetNodeOrNull<Control>("Layer/Control/MarginContainer2");
			if (nodeOrNull != null)
			{
				nodeOrNull.OffsetLeft = -300f;
				nodeOrNull.OffsetTop = -265f;
				nodeOrNull.OffsetRight = 300f;
				nodeOrNull.OffsetBottom = 265f;
				nodeOrNull.MouseFilter = Control.MouseFilterEnum.Pass;
			}
			RichTextLabel textLabel = dialog.GetNodeOrNull<RichTextLabel>("Layer/Control/MarginContainer2/MarginContainer/CenterContainer/TextLabel");
			if (textLabel != null)
			{
				textLabel.Text = ChangelogBbCode;
				textLabel.CustomMinimumSize = new Vector2(500f, 350f);
				textLabel.FitContent = false;
				textLabel.ScrollActive = true;
				textLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
				textLabel.SetMetaUnderline(enable: false);
				textLabel.MouseFilter = Control.MouseFilterEnum.Stop;
				if (fontFile != null)
				{
					textLabel.AddThemeFontOverride("normal_font", fontFile);
				}
				NoticeHandlers handlers = new NoticeHandlers(textLabel);
				textLabel.MetaClicked += handlers.OnMetaClicked;
				Control.GuiInputEventHandler value = handlers.OnGuiInput;
				textLabel.GuiInput += value;
				if (nodeOrNull != null)
				{
					nodeOrNull.GuiInput += value;
				}
				Control nodeOrNull2 = dialog.GetNodeOrNull<Control>("Layer/Control");
				if (nodeOrNull2 != null)
				{
					nodeOrNull2.MouseFilter = Control.MouseFilterEnum.Pass;
					nodeOrNull2.GuiInput += value;
				}
			}
			Control nodeOrNull3 = dialog.GetNodeOrNull<Control>("Layer/Control/ButtonContainer");
			if (nodeOrNull3 != null)
			{
				nodeOrNull3.OffsetLeft = -220f;
				nodeOrNull3.OffsetTop = 157f;
				nodeOrNull3.OffsetRight = 220f;
				nodeOrNull3.OffsetBottom = 217f;
			}
			MainButton nodeOrNull4 = dialog.GetNodeOrNull<MainButton>("Layer/Control/ButtonContainer/ConfirmButton");
			if (nodeOrNull4 != null)
			{
				nodeOrNull4.CustomMinimumSize = new Vector2(400f, 60f);
				nodeOrNull4.text = "ОК";
				Label nodeOrNull5 = dialog.GetNodeOrNull<Label>("Layer/Control/ButtonContainer/ConfirmButton/TextLabel");
				if (nodeOrNull5 != null && fontFile != null)
				{
					nodeOrNull5.AddThemeFontOverride("font", fontFile);
				}
			}
		}
		catch (Exception ex)
		{
			try
			{
				GD.PrintErr("[StartupNoticeManager] ConfigureTipsDialog error: " + ex.Message);
			}
			catch
			{
			}
		}
	}
}
