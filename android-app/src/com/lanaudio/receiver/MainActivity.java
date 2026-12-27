package com.lanaudio.receiver;

import android.app.Activity;
import android.app.AlertDialog;
import android.Manifest;
import android.animation.ValueAnimator;
import android.content.DialogInterface;
import android.content.Intent;
import android.content.Context;
import android.content.SharedPreferences;
import android.content.pm.PackageManager;
import android.content.res.ColorStateList;
import android.graphics.Color;
import android.graphics.Canvas;
import android.graphics.Paint;
import android.graphics.RectF;
import android.graphics.RenderEffect;
import android.graphics.Shader;
import android.graphics.Typeface;
import android.graphics.drawable.Drawable;
import android.graphics.drawable.GradientDrawable;
import android.graphics.drawable.RippleDrawable;
import android.os.Build;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.view.Gravity;
import android.view.View;
import android.view.Window;
import android.view.WindowManager;
import android.widget.AdapterView;
import android.widget.ArrayAdapter;
import android.widget.Button;
import android.widget.FrameLayout;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.Spinner;
import android.widget.Switch;
import android.widget.TextView;

/**
 * Material 3 Expressive receiver console: tonal surfaces, expressive shapes,
 * spring navigation and three focused pages. No user theme engine.
 * All controls remain native Views (no external UI framework dependency).
 */
public final class MainActivity extends Activity {
    private static final String APP_PREFS = "receiver_app_prefs";
    // Android 16-native direction: Material You dynamic roles from the platform
    // (wallpaper/OEM palette, system light/dark). No app-level theme engine.
    private static int BG, CARD, TEXT, MUTED, ACCENT, BLUE_DARK, IDLE, LINE, ON_ACCENT;
    private static int GREEN, ORANGE, WARN_BG, WARN_FG, NEUTRAL_BUTTON, NAV_BG;
    private static int SURFACE_LOW, SURFACE_HIGH;
    private static int[] ROUTE_CONTAINER, ROUTE_ON_CONTAINER, ROUTE_ACTIVE, ROUTE_ON_ACTIVE;
    private static int HERO_ACTIVE_BG, HERO_IDLE_BG, HERO_ERROR_BG;
    private static int SWITCH_THUMB_OFF, SWITCH_TRACK_ON, SWITCH_TRACK_OFF, NAV_ACTIVE_BG, ROUTE_ACTIVE_STROKE;
    private static final String APPEARANCE_KEY = "appearance_mode";
    private boolean systemDark;

    private TextView phase, route, metrics, hint;
    private LinearLayout statusCardView;
    private Button start, stop;
    private Button micButton;
    private TextView micStatus, micMeta;
    private LinearLayout micStatusCardView;
    private boolean micPermissionDenied = false;
    private Button[] routeButtons;
    private Button[] codecButtons;
    private LinearLayout opusPanel, float32Panel, alsaPanel;
    private TextView paramSummary, codecPrompt;
    private ScrollView[] pages;
    private LinearLayout[] pageRoots;
    private Button[] appearanceButtons;
    private NavItemView[] navItems;
    private FrameLayout navShell;
    private View glassSheen;
    private View navIndicator, glassBlobA, glassBlobB;
    private ValueAnimator glassAnimator;
    private Switch keepScreenSwitch, autoStartSwitch;
    private int currentPage = 0;

    private final Handler handler = new Handler(Looper.getMainLooper());
    private boolean initializingParameters = true;
    private final Runnable ticker = new Runnable() {
        @Override public void run() { render(); handler.postDelayed(this, 500); }
    };

    private String appearanceMode() {
        String mode = getSharedPreferences(APP_PREFS, 0).getString(APPEARANCE_KEY, "system");
        return "light".equals(mode) || "dark".equals(mode) ? mode : "system";
    }

    private boolean resolveNight(String mode) {
        if ("dark".equals(mode)) return true;
        if ("light".equals(mode)) return false;
        int mask = getResources().getConfiguration().uiMode & android.content.res.Configuration.UI_MODE_NIGHT_MASK;
        return mask == android.content.res.Configuration.UI_MODE_NIGHT_YES;
    }

    private void applyPlatformMaterial(boolean dark) {
        systemDark = dark;
        if (!dark) {
            BG = Color.rgb(246, 246, 248); CARD = Color.rgb(255, 255, 255);
            TEXT = Color.rgb(20, 20, 24); MUTED = Color.rgb(119, 121, 130);
            ACCENT = Color.rgb(25, 118, 255); BLUE_DARK = Color.rgb(20, 105, 225);
            IDLE = Color.rgb(237, 243, 253); LINE = Color.rgb(236, 237, 241);
            ON_ACCENT = Color.rgb(255, 255, 255); NAV_BG = CARD; NEUTRAL_BUTTON = Color.rgb(235, 237, 241);
            SURFACE_LOW = BG; SURFACE_HIGH = Color.rgb(240, 242, 246);
            GREEN = Color.rgb(22, 131, 80); ORANGE = Color.rgb(180, 100, 0);
            WARN_BG = Color.rgb(255, 238, 238); WARN_FG = Color.rgb(190, 48, 48);
            HERO_ACTIVE_BG = Color.rgb(220, 244, 228); HERO_IDLE_BG = Color.rgb(255, 242, 216); HERO_ERROR_BG = Color.rgb(255, 232, 232);
            SWITCH_THUMB_OFF = Color.rgb(121, 116, 126); SWITCH_TRACK_ON = Color.rgb(220, 205, 243); SWITCH_TRACK_OFF = Color.rgb(231, 224, 236);
            NAV_ACTIVE_BG = Color.rgb(230, 232, 237); ROUTE_ACTIVE_STROKE = Color.rgb(180, 209, 249);
            ROUTE_CONTAINER = new int[]{CARD, CARD, CARD};
            ROUTE_ON_CONTAINER = new int[]{TEXT, TEXT, TEXT};
            ROUTE_ACTIVE = new int[]{Color.rgb(235, 243, 255), Color.rgb(235, 243, 255), Color.rgb(235, 243, 255)};
            ROUTE_ON_ACTIVE = new int[]{ACCENT, ACCENT, ACCENT};
        } else {
            BG = Color.rgb(15, 17, 22); CARD = Color.rgb(27, 30, 38);
            TEXT = Color.rgb(235, 237, 242); MUTED = Color.rgb(167, 173, 186);
            ACCENT = Color.rgb(76, 155, 255); BLUE_DARK = Color.rgb(145, 196, 255);
            IDLE = Color.rgb(29, 44, 64); LINE = Color.rgb(50, 55, 67);
            ON_ACCENT = Color.rgb(5, 21, 43); NAV_BG = CARD; NEUTRAL_BUTTON = Color.rgb(43, 48, 60);
            SURFACE_LOW = BG; SURFACE_HIGH = Color.rgb(36, 40, 50);
            GREEN = Color.rgb(105, 219, 146); ORANGE = Color.rgb(244, 174, 84);
            WARN_BG = Color.rgb(69, 32, 38); WARN_FG = Color.rgb(255, 153, 153);
            HERO_ACTIVE_BG = Color.rgb(23, 58, 44); HERO_IDLE_BG = Color.rgb(57, 43, 23); HERO_ERROR_BG = Color.rgb(74, 36, 41);
            SWITCH_THUMB_OFF = Color.rgb(154, 160, 172); SWITCH_TRACK_ON = Color.rgb(44, 89, 153); SWITCH_TRACK_OFF = Color.rgb(57, 62, 75);
            NAV_ACTIVE_BG = Color.rgb(42, 48, 62); ROUTE_ACTIVE_STROKE = Color.rgb(62, 106, 166);
            ROUTE_CONTAINER = new int[]{CARD, CARD, CARD};
            ROUTE_ON_CONTAINER = new int[]{TEXT, TEXT, TEXT};
            ROUTE_ACTIVE = new int[]{Color.rgb(24, 48, 79), Color.rgb(24, 48, 79), Color.rgb(24, 48, 79)};
            ROUTE_ON_ACTIVE = new int[]{Color.rgb(145, 196, 255), Color.rgb(145, 196, 255), Color.rgb(145, 196, 255)};
        }
    }
    @Override protected void onCreate(Bundle state) {
        systemDark = resolveNight(appearanceMode());
        setTheme(systemDark ? android.R.style.Theme_Material_NoActionBar : android.R.style.Theme_Material_Light_NoActionBar);
        super.onCreate(state);
        requestWindowFeature(Window.FEATURE_NO_TITLE);
        applyPlatformMaterial(systemDark);
        if (state != null) currentPage = state.getInt("currentPage", 0);
        // Drop preferences belonging to removed optional features.
        getSharedPreferences(APP_PREFS, 0).edit().remove("haptic_feedback").remove("show_diagnostics")
                .remove("theme_mode").remove("theme_accent").remove("liquid_glass").apply();
        // Only Opus and FLOAT32 remain. Drop removed PCM and experimental
        // FLOAT/raw-tuning preferences, and migrate an old PCM selection.
        android.content.SharedPreferences receiverPrefs = getSharedPreferences(ReceiverService.PREFS, 0);
        android.content.SharedPreferences.Editor migration = receiverPrefs.edit()
                .remove("pcm_sample_rate").remove("float_sample_rate").remove("pcm_bits")
                .remove("pcm16_dither").remove("float_bits").remove("raw_gain_tenths")
                .remove("float32_clipping");
        String savedCodec = receiverPrefs.getString("codec", "opus");
        if (!"opus".equals(savedCodec) && !"float".equals(savedCodec)) migration.putString("codec", "opus");
        migration.apply();
        Window window = getWindow();
        window.setStatusBarColor(Color.TRANSPARENT);
        window.setNavigationBarColor(Color.TRANSPARENT);
        if (Build.VERSION.SDK_INT >= 30) {
            window.setDecorFitsSystemWindows(false);
        } else {
            window.getDecorView().setSystemUiVisibility(View.SYSTEM_UI_FLAG_LAYOUT_STABLE
                    | View.SYSTEM_UI_FLAG_LAYOUT_HIDE_NAVIGATION | View.SYSTEM_UI_FLAG_LAYOUT_FULLSCREEN);
        }
        if (Build.VERSION.SDK_INT >= 29) {
            window.setStatusBarContrastEnforced(false);
            window.setNavigationBarContrastEnforced(false);
        }
        if (Build.VERSION.SDK_INT >= 23) window.getDecorView().setSystemUiVisibility(
                (systemDark ? 0 : (View.SYSTEM_UI_FLAG_LIGHT_STATUS_BAR | View.SYSTEM_UI_FLAG_LIGHT_NAVIGATION_BAR))
                        | (Build.VERSION.SDK_INT >= 30 ? 0 : (View.SYSTEM_UI_FLAG_LAYOUT_STABLE
                        | View.SYSTEM_UI_FLAG_LAYOUT_HIDE_NAVIGATION | View.SYSTEM_UI_FLAG_LAYOUT_FULLSCREEN)));
        ReceiverService.loadPreferences(this);

        FrameLayout host = new FrameLayout(this);
        host.setBackgroundColor(BG);
        setContentView(host);
        host.setOnApplyWindowInsetsListener(new View.OnApplyWindowInsetsListener() {
            @Override public android.view.WindowInsets onApplyWindowInsets(View v, android.view.WindowInsets insets) {
                if (Build.VERSION.SDK_INT >= 30) {
                    android.graphics.Insets bars = insets.getInsets(android.view.WindowInsets.Type.systemBars() | android.view.WindowInsets.Type.displayCutout());
                    v.setPadding(0, bars.top, 0, bars.bottom);
                } else {
                    v.setPadding(0, insets.getSystemWindowInsetTop(), 0, insets.getSystemWindowInsetBottom());
                }
                return insets;
            }
        });
        pages = new ScrollView[4];
        pageRoots = new LinearLayout[4];
        for (int i = 0; i < pages.length; i++) {
            ScrollView scroll = new ScrollView(this);
            scroll.setFillViewport(true);
            scroll.setClipToPadding(false);
            scroll.setVerticalScrollBarEnabled(false);
            scroll.setBackgroundColor(BG);
            LinearLayout page = new LinearLayout(this);
            page.setOrientation(LinearLayout.VERTICAL);
            page.setPadding(dp(20), dp(20), dp(20), dp(128));
            scroll.addView(page, new ScrollView.LayoutParams(-1, -2));
            host.addView(scroll, new FrameLayout.LayoutParams(-1, -1));
            pages[i] = scroll;
            pageRoots[i] = page;
        }
        buildHomePage(pageRoots[0]);
        buildMicPage(pageRoots[1]);
        buildParameterPage(pageRoots[2]);
        buildAppPage(pageRoots[3]);
        buildNav(host);
        showPage(currentPage, false);

        if (Build.VERSION.SDK_INT >= 33 && checkSelfPermission("android.permission.POST_NOTIFICATIONS") != PackageManager.PERMISSION_GRANTED)
            requestPermissions(new String[]{"android.permission.POST_NOTIFICATIONS"}, 4013);
        if (appFlag("app_auto_start", true)) startForPreferences();
        handler.postDelayed(new Runnable() { @Override public void run() { initializingParameters = false; } }, 800);
        render();
    }

    private void buildHomePage(LinearLayout page) {
        brandHeader(page, "LAN Audio");
        LinearLayout statusCard = new LinearLayout(this);
        statusCard.setOrientation(LinearLayout.VERTICAL);
        statusCard.setPadding(dp(20), dp(18), dp(20), dp(18));
        GradientDrawable hero = new GradientDrawable(); hero.setColor(HERO_ACTIVE_BG); hero.setCornerRadius(dp(24));
        statusCard.setBackground(hero);
        statusCardView = statusCard;
        LinearLayout.LayoutParams hlp = new LinearLayout.LayoutParams(-1, -2); hlp.setMargins(0, dp(3), 0, dp(2)); page.addView(statusCard, hlp);
        phase = text(ReceiverService.phase, 26, TEXT, Typeface.BOLD);
        phase.setLineSpacing(dp(2), 1.0f);
        statusCard.addView(phase);
        route = text("", 15, TEXT, Typeface.BOLD);
        route.setLineSpacing(dp(3), 1.0f);
        add(statusCard, route, 0, 10, 0, 0);
        metrics = text("", 14, MUTED, Typeface.NORMAL);
        metrics.setLineSpacing(dp(4), 1.0f);

        LinearLayout buttons = new LinearLayout(this);
        buttons.setOrientation(LinearLayout.HORIZONTAL);
        add(page, buttons, 0, 12, 0, 0);
        start = button("启动接收", ACCENT, ON_ACCENT);
        stop = button("停止", NEUTRAL_BUTTON, TEXT);
        LinearLayout.LayoutParams lpStart = new LinearLayout.LayoutParams(0, dp(50), 1.35f);
        lpStart.setMargins(0, 0, dp(9), 0);
        buttons.addView(start, lpStart);
        buttons.addView(stop, new LinearLayout.LayoutParams(0, dp(50), 0.65f));

        LinearLayout routeCard = card(page);
        routeCard.addView(text("运行方式", 18, TEXT, Typeface.BOLD));
        routeButtons = new Button[2];
        addRouteOption(routeCard, 0, "免 root / AudioTrack", "", "audiotrack");
        addRouteOption(routeCard, 1, "root / ALSA 兼容", "", "alsa");

        LinearLayout detailsCard = card(page);
        detailsCard.addView(text("连接详情", 18, TEXT, Typeface.BOLD));
        add(detailsCard, metrics, 0, 8, 0, 0);
        hint = text("", 13, WARN_FG, Typeface.NORMAL);
        hint.setVisibility(View.GONE);
        add(page, hint, 0, 12, 0, 0);
        start.setOnClickListener(new View.OnClickListener() { @Override public void onClick(View v) { startForPreferences(); } });
        stop.setOnClickListener(new View.OnClickListener() { @Override public void onClick(View v) { stopService(new Intent(MainActivity.this, ReceiverService.class)); } });
    }
    private void addRouteOption(LinearLayout parent, int index, String title, String subtitle, String value) {
        Button b = button(subtitle.length() > 0 ? title + "\r\n" + subtitle : title, CARD, TEXT);
        b.setTag(value);
        b.setAllCaps(false);
        b.setGravity(Gravity.CENTER_VERTICAL | Gravity.START);
        b.setPadding(dp(16), dp(9), dp(16), dp(9));
        b.setTextSize(14);
        b.setLineSpacing(dp(3), 1.0f);
        LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(-1, dp(subtitle.length() > 0 ? 72 : 56));
        lp.setMargins(0, dp(index == 0 ? 8 : 6), 0, 0);
        parent.addView(b, lp);
        routeButtons[index] = b;
        b.setOnClickListener(new View.OnClickListener() { @Override public void onClick(View v) { chooseRoute((String) v.getTag()); } });
    }
    private void buildMicPage(LinearLayout page) {
        heroHeader(page, "", "麦克风", "");
        LinearLayout statusCard = new LinearLayout(this);
        statusCard.setOrientation(LinearLayout.VERTICAL);
        statusCard.setPadding(dp(20), dp(18), dp(20), dp(18));
        GradientDrawable hero = new GradientDrawable();
        hero.setColor(HERO_IDLE_BG);
        hero.setCornerRadius(dp(24));
        statusCard.setBackground(hero);
        micStatusCardView = statusCard;
        LinearLayout.LayoutParams hlp = new LinearLayout.LayoutParams(-1, -2);
        hlp.setMargins(0, dp(3), 0, dp(2));
        page.addView(statusCard, hlp);
        micStatus = text("未开启", 26, TEXT, Typeface.BOLD);
        micStatus.setLineSpacing(dp(2), 1.0f);
        statusCard.addView(micStatus);
        micMeta = text("手机 → 电脑", 15, TEXT, Typeface.BOLD);
        micMeta.setLineSpacing(dp(3), 1.0f);
        add(statusCard, micMeta, 0, 10, 0, 0);
        add(statusCard, text("PCM16 · 48 kHz · 单声道", 13, MUTED, Typeface.NORMAL), 0, 8, 0, 0);
        micButton = button("开启手机麦克风", ACCENT, ON_ACCENT);
        LinearLayout.LayoutParams blp = new LinearLayout.LayoutParams(-1, dp(52));
        blp.setMargins(0, dp(12), 0, 0);
        page.addView(micButton, blp);
        micButton.setOnClickListener(new View.OnClickListener() {
            @Override public void onClick(View v) {
                if (PhoneMic.isActive()) {
                    sendAction(ReceiverService.ACTION_MIC_STOP);
                } else if (checkSelfPermission(Manifest.permission.RECORD_AUDIO) != PackageManager.PERMISSION_GRANTED) {
                    micPermissionDenied = true;
                    requestPermissions(new String[]{Manifest.permission.RECORD_AUDIO}, 4014);
                } else {
                    micPermissionDenied = false;
                    sendAction(ReceiverService.ACTION_MIC_START);
                }
                render();
            }
        });
    }
    private void buildParameterPage(LinearLayout page) {
        heroHeader(page, "", "传输参数", "");
        LinearLayout paramCard = card(page);
        paramCard.addView(text("当前方案", 15, TEXT, Typeface.BOLD));
        paramSummary = text("", 13, BLUE_DARK, Typeface.BOLD);
        paramSummary.setLineSpacing(dp(3), 1.0f);
        add(paramCard, paramSummary, 0, 7, 0, 12);
        codecPrompt = text("发送编码", 13, MUTED, Typeface.BOLD);
        add(paramCard, codecPrompt, 0, 0, 0, 6);
        codecButtons = addChoices(paramCard, new String[]{"Opus", "FLOAT32"}, new String[]{"opus", "float"}, new View.OnClickListener() {
            @Override public void onClick(View v) { chooseCodec((String) v.getTag()); }
        });

        opusPanel = new LinearLayout(this); opusPanel.setOrientation(LinearLayout.VERTICAL);
        add(paramCard, opusPanel, 0, 14, 0, 0);
        add(opusPanel, text("Opus 编码配置", 16, TEXT, Typeface.BOLD), 0, 0, 0, 3);
        addSpinnerRow(opusPanel, "Opus码率", new String[]{"16 kbps","24 kbps","32 kbps","48 kbps","64 kbps","80 kbps","96 kbps","112 kbps","128 kbps","160 kbps","192 kbps","224 kbps","256 kbps"}, new String[]{"16","24","32","48","64","80","96","112","128","160","192","224","256"}, String.valueOf(ReceiverService.preferredOpusBitrateKbps), "opus_bitrate_kbps");
        addSpinnerRow(opusPanel, "Opus复杂度", new String[]{"0（最快）","1","2","3","4","5","6（默认）","7","8","9","10（最高）"}, new String[]{"0","1","2","3","4","5","6","7","8","9","10"}, String.valueOf(ReceiverService.preferredOpusComplexity), "opus_complexity");
        addSpinnerRow(opusPanel, "Opus码率模式", new String[]{"CBR（固定码率，默认）", "VBR（可变码率）"}, new String[]{"0","1"}, ReceiverService.preferredOpusVbr ? "1" : "0", "opus_vbr");
        addSpinnerRow(opusPanel, "Opus FEC", new String[]{"关闭", "开启（默认）"}, new String[]{"0","1"}, ReceiverService.preferredOpusFec ? "1" : "0", "opus_fec");
        addSpinnerRow(opusPanel, "Opus丢包提示", new String[]{"0%","1%","2%","3%","5%","10%（默认）","15%","20%","30%","50%"}, new String[]{"0","1","2","3","5","10","15","20","30","50"}, String.valueOf(ReceiverService.preferredOpusLossPercent), "opus_loss_percent");

        float32Panel = new LinearLayout(this); float32Panel.setOrientation(LinearLayout.VERTICAL);
        add(paramCard, float32Panel, 0, 14, 0, 0);
        add(float32Panel, text("FLOAT32 原始音频", 16, TEXT, Typeface.BOLD), 0, 0, 0, 3);
        String[] rateLabels = new String[]{"8 kHz","11.025 kHz","12 kHz","16 kHz","22.05 kHz","24 kHz","32 kHz","44.1 kHz","48 kHz（默认）","64 kHz","88.2 kHz","96 kHz","128 kHz","176.4 kHz","192 kHz","352.8 kHz","384 kHz","705.6 kHz","768 kHz"};
        String[] rateValues = new String[]{"8000","11025","12000","16000","22050","24000","32000","44100","48000","64000","88200","96000","128000","176400","192000","352800","384000","705600","768000"};
        alsaPanel = new LinearLayout(this); alsaPanel.setOrientation(LinearLayout.VERTICAL);
        add(paramCard, alsaPanel, 0, 14, 0, 0);
        add(alsaPanel, text("ALSA 输出配置", 16, TEXT, Typeface.BOLD), 0, 0, 0, 3);
        addSpinnerRow(alsaPanel, "ALSA输出格式", new String[]{"8-bit无符号（U8）", "16-bit（S16_LE）", "24-bit（S24_LE）", "32-bit（S32_LE，默认）", "32-bit浮点（FLOAT_LE）", "64-bit浮点（FLOAT64_LE）"}, new String[]{"U8","S16_LE","S24_LE","S32_LE","FLOAT_LE","FLOAT64_LE"}, ReceiverService.preferredAlsaFormat, "alsa_format");
        addSpinnerRow(alsaPanel, "ALSA输出采样率", rateLabels, rateValues, String.valueOf(ReceiverService.preferredAlsaRate), "alsa_sample_rate");

        add(paramCard, text("通用接收参数", 16, TEXT, Typeface.BOLD), 0, 18, 0, 2);
        addSpinnerRow(paramCard, "接收缓冲目标", new String[]{"50 ms（实验）","100 ms（实验）","200 ms","300 ms","500 ms","800 ms","1000 ms"}, new String[]{"50","100","200","300","500","800","1000"}, String.valueOf(ReceiverService.preferredReceiverLatencyMs), "receiver_latency_ms");
    }

    private void buildAppPage(LinearLayout page) {
        heroHeader(page, "", "设置", "");

        LinearLayout appearance = card(page);
        appearance.addView(text("外观", 17, TEXT, Typeface.BOLD));
        add(appearance, text("主题", 13, MUTED, Typeface.BOLD), 0, 8, 0, 6);
        appearanceButtons = addChoices(appearance, new String[]{"跟随系统", "浅色", "深色"}, new String[]{"system", "light", "dark"}, new View.OnClickListener() {
            @Override public void onClick(View v) { chooseAppearance((String) v.getTag()); }
        });
        markChoice(appearanceButtons, appearanceMode());

        LinearLayout behavior = card(page);
        behavior.addView(text("接收行为", 17, TEXT, Typeface.BOLD));
        autoStartSwitch = addSwitchRow(behavior, "打开界面时自动启动接收", "", "app_auto_start", true, null);
        keepScreenSwitch = addSwitchRow(behavior, "界面打开时保持亮屏", "", "keep_screen_on", false, new View.OnClickListener() { @Override public void onClick(View v) { applyKeepScreen(); } });

        LinearLayout about = card(page);
        about.addView(text("关于", 17, TEXT, Typeface.BOLD));
        add(about, text("LAN Audio Receiver 1.0.0", 16, TEXT, Typeface.BOLD), 0, 10, 0, 2);
        Button reset = button("重置全部设置", WARN_BG, WARN_FG);
        LinearLayout.LayoutParams resetLp = new LinearLayout.LayoutParams(-1, dp(50));
        resetLp.setMargins(0, dp(18), 0, 0);
        page.addView(reset, resetLp);
        reset.setOnClickListener(new View.OnClickListener() { @Override public void onClick(View v) {
            new AlertDialog.Builder(MainActivity.this).setTitle("重置全部设置？").setMessage("将恢复手机接收端默认路线（免root）、编码参数和设置项。Windows 自己的配置不会修改。")
                    .setNegativeButton("取消", null).setPositiveButton("重置", new DialogInterface.OnClickListener() { @Override public void onClick(DialogInterface d, int w) {
                        getSharedPreferences(ReceiverService.PREFS, 0).edit().clear().apply();
                        getSharedPreferences(APP_PREFS, 0).edit().clear().apply();
                        ReceiverService.loadPreferences(MainActivity.this);
                        sendAction(ReceiverService.ACTION_RELOAD);
                        recreate();
                    } }).show();
        } });
    }

    private void chooseAppearance(String mode) {
        getSharedPreferences(APP_PREFS, 0).edit().putString(APPEARANCE_KEY, mode).apply();
        recreate();
    }

    private Switch addSwitchRow(LinearLayout parent, String title, String subtitle, final String key, boolean fallback, final View.OnClickListener after) {
        LinearLayout row = new LinearLayout(this);
        row.setOrientation(LinearLayout.HORIZONTAL);
        row.setGravity(Gravity.CENTER_VERTICAL);
        LinearLayout.LayoutParams rlp = new LinearLayout.LayoutParams(-1, -2);
        rlp.setMargins(0, dp(12), 0, 0);
        parent.addView(row, rlp);
        LinearLayout copy = new LinearLayout(this);
        copy.setOrientation(LinearLayout.VERTICAL);
        copy.addView(text(title, 15, TEXT, Typeface.BOLD));
        if (subtitle.length() > 0) {
            TextView sub = text(subtitle, 12, MUTED, Typeface.NORMAL);
            sub.setPadding(0, dp(3), 0, 0);
            copy.addView(sub);
        }
        row.addView(copy, new LinearLayout.LayoutParams(0, -2, 1f));
        final Switch sw = new Switch(this);
        sw.setShowText(false);
        sw.setChecked(appFlag(key, fallback));
        sw.setThumbTintList(new ColorStateList(new int[][]{ {android.R.attr.state_checked}, {-android.R.attr.state_checked} }, new int[]{ACCENT, SWITCH_THUMB_OFF}));
        sw.setTrackTintList(new ColorStateList(new int[][]{ {android.R.attr.state_checked}, {-android.R.attr.state_checked} }, new int[]{SWITCH_TRACK_ON, SWITCH_TRACK_OFF}));
        sw.setContentDescription(title);
        row.addView(sw, new LinearLayout.LayoutParams(dp(56), dp(48)));
        sw.setOnClickListener(new View.OnClickListener() { @Override public void onClick(View v) {
            setAppFlag(key, sw.isChecked());
            if (after != null) after.onClick(v);
        } });
        return sw;
    }

    private void buildNav(FrameLayout host) {
        navShell = new FrameLayout(this);
        navShell.setClipToOutline(true);
        navShell.setElevation(dp(14));
        glassBlobA = new View(this); glassBlobB = new View(this);
        FrameLayout.LayoutParams blpA = new FrameLayout.LayoutParams(dp(96), dp(52));
        blpA.gravity = Gravity.START | Gravity.CENTER_VERTICAL;
        navShell.addView(glassBlobA, blpA);
        FrameLayout.LayoutParams blpB = new FrameLayout.LayoutParams(dp(74), dp(46));
        blpB.gravity = Gravity.START | Gravity.CENTER_VERTICAL;
        navShell.addView(glassBlobB, blpB);
        glassSheen = new View(this);
        FrameLayout.LayoutParams sheenLp = new FrameLayout.LayoutParams(dp(116), -1);
        sheenLp.gravity = Gravity.START | Gravity.CENTER_VERTICAL;
        navShell.addView(glassSheen, sheenLp);
        navIndicator = new View(this);
        FrameLayout.LayoutParams ilp = new FrameLayout.LayoutParams(dp(100), dp(58));
        ilp.gravity = Gravity.START | Gravity.TOP;
        ilp.setMargins(dp(6), dp(6), 0, 0);
        navShell.addView(navIndicator, ilp);
        if (Build.VERSION.SDK_INT >= 31) {
            try {
                RenderEffect blur = RenderEffect.createBlurEffect(dp(18), dp(18), Shader.TileMode.CLAMP);
                glassSheen.setRenderEffect(blur);
            } catch (Throwable ignored) { }
        }
        LinearLayout row = new LinearLayout(this);
        row.setOrientation(LinearLayout.HORIZONTAL);
        row.setPadding(dp(6), dp(6), dp(6), dp(6));
        navShell.addView(row, new FrameLayout.LayoutParams(-1, -1));
        navItems = new NavItemView[4];
        String[] names = new String[]{"接收", "麦克风", "参数", "设置"};
        for (int i = 0; i < names.length; i++) {
            final int index = i;
            NavItemView item = new NavItemView(this, i, names[i]);
            row.addView(item, new LinearLayout.LayoutParams(0, -1, 1f));
            navItems[i] = item;
            item.setOnClickListener(new View.OnClickListener() { @Override public void onClick(View v) { showPage(index, true); } });
            item.setOnTouchListener(new View.OnTouchListener() {
                @Override public boolean onTouch(View v, android.view.MotionEvent event) {
                    int action = event.getActionMasked();
                    if (action == android.view.MotionEvent.ACTION_DOWN) {
                        v.animate().cancel();
                        v.animate().scaleX(0.90f).scaleY(0.90f).setDuration(110).start();
                    } else if (action == android.view.MotionEvent.ACTION_UP || action == android.view.MotionEvent.ACTION_CANCEL) {
                        v.animate().cancel();
                        v.animate().scaleX(1f).scaleY(1f).setDuration(460)
                                .setInterpolator(new android.view.animation.OvershootInterpolator(1.6f)).start();
                    }
                    return false;
                }
            });
        }
        FrameLayout.LayoutParams nlp = new FrameLayout.LayoutParams(-1, dp(70));
        nlp.gravity = Gravity.BOTTOM | Gravity.CENTER_HORIZONTAL;
        nlp.setMargins(dp(18), 0, dp(18), dp(18));
        host.addView(navShell, nlp);
        applyNavStyle(false);
    }

    private void showPage(int index, boolean feedback) {
        currentPage = index;
        for (int i = 0; i < pages.length; i++) pages[i].setVisibility(i == index ? View.VISIBLE : View.GONE);
        applyNavStyle(feedback);
    }

    private void positionIndicator(final boolean animate) {
        if (navShell == null || navIndicator == null) return;
        int width = navShell.getWidth();
        if (width <= 0) {
            navShell.post(new Runnable() { @Override public void run() { positionIndicator(animate); } });
            return;
        }
        int cell = (width - dp(12)) / 4;
        FrameLayout.LayoutParams lp = (FrameLayout.LayoutParams) navIndicator.getLayoutParams();
        lp.width = cell; lp.height = Math.max(dp(40), navShell.getHeight() - dp(12));
        navIndicator.setLayoutParams(lp);
        float target = currentPage * cell;
        navIndicator.animate().cancel();
        if (animate) {
            navIndicator.animate().translationX(target).setDuration(560)
                    .setInterpolator(new android.view.animation.OvershootInterpolator(0.82f)).start();
        } else navIndicator.setTranslationX(target);
    }

    private void applyNavStyle(boolean startAnim) {
        if (navShell == null || navItems == null) return;
        GradientDrawable shell = new GradientDrawable();
        shell.setShape(GradientDrawable.RECTANGLE);
        shell.setCornerRadius(dp(35));
        shell.setColor(NAV_BG);
        shell.setStroke(dp(1), LINE);
        navShell.setBackground(shell);
        glassBlobA.setVisibility(View.GONE); glassBlobB.setVisibility(View.GONE); glassSheen.setVisibility(View.GONE);
        GradientDrawable capsule = new GradientDrawable();
        capsule.setCornerRadius(dp(29));
        capsule.setColor(NAV_ACTIVE_BG);
        navIndicator.setBackground(capsule);
        for (int i = 0; i < navItems.length; i++) navItems[i].setNavState(i == currentPage);
        positionIndicator(startAnim);
    }
    private boolean appFlag(String key, boolean fallback) { return getSharedPreferences(APP_PREFS, 0).getBoolean(key, fallback); }
    private void setAppFlag(String key, boolean value) { getSharedPreferences(APP_PREFS, 0).edit().putBoolean(key, value).apply(); }
    private void applyKeepScreen() {
        if (appFlag("keep_screen_on", false)) getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        else getWindow().clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
    }

    private void heroHeader(LinearLayout parent, String eyebrow, String title, String subtitle) {
        add(parent, text(title, 34, TEXT, Typeface.NORMAL), 0, 0, 0, subtitle.length() > 0 ? 0 : 12);
        if (subtitle.length() > 0) add(parent, text(subtitle, 14, MUTED, Typeface.NORMAL), 0, 8, 0, 12);
    }
    private void brandHeader(LinearLayout parent, String title) {
        LinearLayout row = new LinearLayout(this);
        row.setOrientation(LinearLayout.HORIZONTAL);
        row.setGravity(Gravity.CENTER_VERTICAL);
        int logoId = getResources().getIdentifier("brand_logo", "drawable", getPackageName());
        if (logoId != 0) {
            ImageView logo = new ImageView(this);
            logo.setImageResource(logoId);
            logo.setScaleType(ImageView.ScaleType.FIT_CENTER);
            logo.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO);
            LinearLayout.LayoutParams logoLp = new LinearLayout.LayoutParams(dp(46), dp(46));
            logoLp.setMargins(0, 0, dp(12), 0);
            row.addView(logo, logoLp);
        }
        row.addView(text(title, 34, TEXT, Typeface.NORMAL), new LinearLayout.LayoutParams(-2, -2));
        add(parent, row, 0, 0, 0, 12);
    }
    private void section(LinearLayout parent, String title, String subtitle) {
        add(parent, text(title, 18, TEXT, Typeface.BOLD), 0, 22, 0, subtitle.length() > 0 ? 0 : 6);
        if (subtitle.length() > 0) add(parent, text(subtitle, 12, MUTED, Typeface.NORMAL), 0, 4, 0, 0);
    }
    private TextView pill(String label, int bgColor, int fgColor) {
        TextView v = text(label, 12, fgColor, Typeface.BOLD);
        v.setGravity(Gravity.CENTER);
        GradientDrawable g = new GradientDrawable(); g.setColor(bgColor); g.setCornerRadius(dp(18));
        v.setBackground(g); v.setPadding(dp(12), dp(5), dp(12), dp(5));
        return v;
    }

    private LinearLayout card(LinearLayout root) {
        LinearLayout card = new LinearLayout(this);
        card.setOrientation(LinearLayout.VERTICAL);
        card.setPadding(dp(19), dp(18), dp(19), dp(18));
        GradientDrawable bg = new GradientDrawable();
        bg.setColor(CARD); bg.setCornerRadius(dp(26)); bg.setStroke(dp(1), LINE);
        card.setBackground(bg);
        card.setElevation(dp(0.6f));
        LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(-1, -2);
        lp.setMargins(0, dp(12), 0, 0);
        root.addView(card, lp);
        return card;
    }

    private Button[] addChoices(LinearLayout parent, String[] labels, String[] values, View.OnClickListener listener) {
        Button[] buttons = new Button[labels.length];
        LinearLayout row = null;
        for (int i = 0; i < labels.length; i++) {
            int col = i % 3;
            if (col == 0) {
                row = new LinearLayout(this);
                row.setOrientation(LinearLayout.HORIZONTAL);
                LinearLayout.LayoutParams rlp = new LinearLayout.LayoutParams(-1, -2);
                if (i > 0) rlp.setMargins(0, dp(8), 0, 0);
                parent.addView(row, rlp);
            }
            Button b = button(labels[i], IDLE, ACCENT);
            b.setTextSize(14); b.setTag(values[i]); b.setOnClickListener(listener);
            LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(0, dp(44), 1f);
            if (col > 0) lp.setMargins(dp(6), 0, 0, 0);
            row.addView(b, lp); buttons[i] = b;
        }
        return buttons;
    }

    private void chooseRoute(String value) {
        getSharedPreferences(ReceiverService.PREFS, 0).edit().putString("route", value).apply();
        ReceiverService.loadPreferences(this);
        startForPreferences();
        render();
    }

    private void chooseCodec(String value) {
        getSharedPreferences(ReceiverService.PREFS, 0).edit().putString("codec", value).apply();
        ReceiverService.loadPreferences(this);
        sendAction(ReceiverService.ACTION_RELOAD);
        render();
    }

    private void updateCodecPanels() {
        boolean alsaMode = "alsa".equals(ReceiverService.preferredRoute) || "alsa".equals(ReceiverService.engineMode);
        for (Button b : codecButtons) b.setVisibility(alsaMode ? View.GONE : View.VISIBLE);
        codecPrompt.setVisibility(alsaMode ? View.GONE : View.VISIBLE);
        if (!alsaMode) codecPrompt.setText("发送编码");
        opusPanel.setVisibility(!alsaMode && "opus".equals(ReceiverService.preferredCodec) ? View.VISIBLE : View.GONE);
        float32Panel.setVisibility(!alsaMode && "float".equals(ReceiverService.preferredCodec) ? View.VISIBLE : View.GONE);
        alsaPanel.setVisibility(alsaMode ? View.VISIBLE : View.GONE);
        if (!alsaMode) markChoice(codecButtons, ReceiverService.preferredCodec);
    }

    private String describeTransport() {
        if ("alsa".equals(ReceiverService.preferredRoute) || "alsa".equals(ReceiverService.engineMode)) {
            return "root ALSA · " + ReceiverService.preferredAlsaFormat + " / " + ReceiverService.preferredAlsaRate + " Hz";
        }
        if ("float".equals(ReceiverService.preferredCodec)) {
            return "FLOAT32 · 2声道";
        }
        return "Opus · " + ReceiverService.preferredOpusBitrateKbps + " kbps · " + (ReceiverService.preferredOpusVbr ? "VBR" : "CBR");
    }

    private void updateParamSummary() {
        paramSummary.setText(describeTransport());
    }

    private Spinner addSpinnerRow(LinearLayout parent, String label, final String[] labels, final String[] values, String current, final String key) {
        LinearLayout row = new LinearLayout(this);
        row.setOrientation(LinearLayout.HORIZONTAL);
        row.setGravity(Gravity.CENTER_VERTICAL);
        LinearLayout.LayoutParams rlp = new LinearLayout.LayoutParams(-1, dp(52));
        rlp.setMargins(0, dp(5), 0, 0);
        parent.addView(row, rlp);
        TextView title = text(label, 14, TEXT, Typeface.NORMAL);
        row.addView(title, new LinearLayout.LayoutParams(dp(118), dp(48)));
        Spinner spinner = new Spinner(this);
        ArrayAdapter<String> adapter = new ArrayAdapter<String>(this, android.R.layout.simple_spinner_item, labels) {
            @Override public View getView(int position, View convertView, android.view.ViewGroup parent) {
                TextView v = (TextView) super.getView(position, convertView, parent);
                v.setTextColor(TEXT); v.setTextSize(15); v.setTypeface(Typeface.create("sans-serif", Typeface.NORMAL));
                return v;
            }
            @Override public View getDropDownView(int position, View convertView, android.view.ViewGroup parent) {
                TextView v = (TextView) super.getDropDownView(position, convertView, parent);
                v.setTextColor(TEXT); v.setTextSize(15); v.setBackgroundColor(CARD);
                v.setPadding(dp(16), dp(12), dp(16), dp(12));
                return v;
            }
        };
        adapter.setDropDownViewResource(android.R.layout.simple_spinner_dropdown_item);
        spinner.setAdapter(adapter);
        int selected = 0;
        for (int i = 0; i < values.length; i++) if (values[i].equals(current)) selected = i;
        spinner.setSelection(selected);
        LinearLayout.LayoutParams slp = new LinearLayout.LayoutParams(0, dp(48), 1f);
        row.addView(spinner, slp);
        final boolean[] userSelected = new boolean[]{false};
        spinner.setOnTouchListener(new View.OnTouchListener() {
            @Override public boolean onTouch(View v, android.view.MotionEvent event) {
                if (event.getAction() == android.view.MotionEvent.ACTION_DOWN) userSelected[0] = true;
                return false;
            }
        });
        spinner.setOnItemSelectedListener(new AdapterView.OnItemSelectedListener() {
            @Override public void onItemSelected(AdapterView<?> parentView, View view, int position, long id) {
                // Android fires selection callbacks for programmatic/restored state too.
                // Only a real gesture on this Spinner may persist a preference.
                if (initializingParameters || !userSelected[0]) return;
                String value = values[position];
                SharedPreferences.Editor editor = getSharedPreferences(ReceiverService.PREFS, 0).edit();
                if ("wire_format".equals(key) || "opus_application".equals(key) || "opus_signal".equals(key) || "opus_bandwidth".equals(key) || "float32_clipping".equals(key) || "alsa_format".equals(key)) editor.putString(key, value);
                else if ("opus_vbr".equals(key) || "opus_fec".equals(key) || "opus_dtx".equals(key) || "opus_constrained_vbr".equals(key) || "pcm16_dither".equals(key)) editor.putBoolean(key, "1".equals(value));
                else editor.putInt(key, Integer.parseInt(value));
                editor.apply();
                ReceiverService.loadPreferences(MainActivity.this);
                sendAction(ReceiverService.ACTION_RELOAD);
                render();
            }
            @Override public void onNothingSelected(AdapterView<?> parentView) { }
        });
        return spinner;
    }

    private String actionForPreferences() {
        if ("alsa".equals(ReceiverService.preferredRoute)) return ReceiverService.ACTION_START_ALSA;
        if ("audiotrack".equals(ReceiverService.preferredRoute)) return ReceiverService.ACTION_START;
        return ReceiverService.ACTION_START;
    }
    private void startForPreferences() { sendAction(actionForPreferences()); }
    private void sendAction(String action) {
        try {
            Intent i = new Intent(this, ReceiverService.class).setAction(action);
            if (Build.VERSION.SDK_INT >= 26) startForegroundService(i); else startService(i);
            if (hint != null) { hint.setText(""); hint.setVisibility(View.GONE); }
        } catch (Throwable t) {
            if (hint != null) { hint.setText("启动失败：" + t.getClass().getSimpleName() + " " + t.getMessage()); hint.setVisibility(View.VISIBLE); }
        }
    }

    private void markChoice(Button[] buttons, String selected) {
        for (int i = 0; i < buttons.length; i++) {
            Button b = buttons[i];
            boolean active = selected.equals(b.getTag());
            GradientDrawable g = new GradientDrawable();
            if (buttons == routeButtons) {
                String[] routeText = new String[]{
                        "免 root / AudioTrack",
                        "root / ALSA 兼容"};
                b.setText((active ? "●  " : "○  ") + routeText[i]);
                b.setTextColor(active ? ROUTE_ON_ACTIVE[i] : ROUTE_ON_CONTAINER[i]);
                g.setColor(active ? ROUTE_ACTIVE[i] : ROUTE_CONTAINER[i]);
                g.setCornerRadius(dp(20));
                g.setStroke(dp(active ? 2 : 1), active ? ROUTE_ACTIVE_STROKE : LINE);
            } else {
                b.setTextColor(active ? ON_ACCENT : BLUE_DARK);
                g.setColor(active ? ACCENT : IDLE); g.setCornerRadius(dp(22));
            }
            b.setBackground(ripple(g, systemDark ? 0x40FFFFFF : 0x281D1B20));
        }
    }

    private void render() {
        if (phase == null) return;
        metrics.setVisibility(View.VISIBLE);
        markChoice(routeButtons, ReceiverService.preferredRoute);
        if (appearanceButtons != null) markChoice(appearanceButtons, appearanceMode());
        updateParamSummary();
        updateCodecPanels();
        boolean rootMode = "alsa".equals(ReceiverService.engineMode);
        boolean working = ReceiverService.active && (rootMode ? ReceiverService.rootAlsaRunning : ReceiverService.usbReady);
        phase.setText(working ? "工作中" : ReceiverService.phase);
        GradientDrawable heroBg = new GradientDrawable();
        heroBg.setColor(working ? HERO_ACTIVE_BG : HERO_IDLE_BG);
        heroBg.setCornerRadius(dp(24));
        if (statusCardView != null) statusCardView.setBackground(heroBg);
        if (rootMode) {
            boolean waitingDac = ReceiverService.rootAlsaId.isEmpty() && ReceiverService.rootAlsaCard < 0;
            route.setText(ReceiverService.rootAlsaRunning
                    ? "实际后端：root ALSA（USB DAC）"
                    : (waitingDac ? "实际后端：root ALSA（等待 USB DAC）" : "实际后端：root ALSA（" + ReceiverService.rootAlsaMessage + "）"));
            metrics.setText((waitingDac ? "输出设备：未连接 USB DAC" : "输出设备：USB DAC（hw:" + ReceiverService.rootAlsaCard + ",0），2声道") + "\n"
                    + (ReceiverService.rootAlsaRunning ? "输出格式：" : "目标格式：") + ReceiverService.rootAlsaFormat + " / " + ReceiverService.rootAlsaRate + " Hz\n"
                + "网络：UDP / S32\n"
                    + "helper自动重启：" + ReceiverService.helperRestarts + " 次　错误：" + ReceiverService.errors);
        } else {
            boolean usb = ReceiverService.usbReady;
            if (usb) {
                long stable = ReceiverService.usbStableSinceMs == 0 ? 0 : System.currentTimeMillis() - ReceiverService.usbStableSinceMs;
                boolean unstable = ReceiverService.usbRouteErrors > 0 && stable < 60000;
                route.setText("实际后端：AudioTrack（免root）\nUSB DAC" + (unstable ? "，USB连接不稳定" : ""));
            } else {
                route.setText("实际后端：AudioTrack（免root）\n未检测到 USB DAC");
            }
            metrics.setText((ReceiverService.sampleRate > 0 ? "正在接收 " + ReceiverService.wireFormat.toUpperCase(java.util.Locale.US) + "，输出 " + (ReceiverService.sampleRate/1000) + " kHz" : "等待 Windows 发送端") + "\n"
                    + "欠载：" + ReceiverService.underruns + "　　PLC：" + ReceiverService.plcFrameCount + "　　错误：" + ReceiverService.errors + "\n"
                    + "接收缓冲目标 " + ReceiverService.targetLatencyMs + " ms");
        }
        if (micButton != null && micStatus != null) {
            boolean micActive = PhoneMic.isActive();
            micButton.setText(micActive ? "停止手机麦克风" : "开启手机麦克风");
            String micState = PhoneMic.state();
            String micText, micMetaText;
            int micBg;
            if (micActive) {
                if ("sending".equals(micState)) {
                    micText = "正在发送";
                    micMetaText = "手机 → 电脑 · " + String.format(java.util.Locale.US, "%.1f", PhoneMic.framesSent() / 48000.0) + " 秒";
                    micBg = HERO_ACTIVE_BG;
                } else {
                    micText = "connecting".equals(micState) ? "正在连接" : "等待电脑";
                    micMetaText = "手机麦克风已开启";
                    micBg = HERO_IDLE_BG;
                }
            } else if ("error".equals(micState)) {
                micText = "无法开启";
                micMetaText = PhoneMic.error().length() > 0 ? PhoneMic.error() : "麦克风无法启动";
                micBg = HERO_ERROR_BG;
            } else if (micPermissionDenied) {
                micText = "需要麦克风权限";
                micMetaText = "点下方按钮授权";
                micBg = HERO_ERROR_BG;
            } else {
                micText = "未开启";
                micMetaText = "手机 → 电脑";
                micBg = HERO_IDLE_BG;
            }
            micStatus.setText(micText);
            micStatus.setTextColor(TEXT);
            if (micMeta != null) micMeta.setText(micMetaText);
            if (micStatusCardView != null) {
                GradientDrawable micBgDrawable = new GradientDrawable();
                micBgDrawable.setColor(micBg);
                micBgDrawable.setCornerRadius(dp(24));
                micStatusCardView.setBackground(micBgDrawable);
            }
        }
        route.setTextColor(TEXT);
        start.setEnabled(!ReceiverService.active); start.setAlpha(ReceiverService.active ? 0.48f : 1f);
        stop.setEnabled(ReceiverService.active); stop.setAlpha(ReceiverService.active ? 1f : 0.45f);
    }

    @Override public void onRequestPermissionsResult(int requestCode, String[] permissions, int[] grantResults) {
        super.onRequestPermissionsResult(requestCode, permissions, grantResults);
        if (requestCode != 4014) return;
        boolean granted = grantResults.length > 0 && grantResults[0] == PackageManager.PERMISSION_GRANTED;
        micPermissionDenied = !granted;
        if (granted) sendAction(ReceiverService.ACTION_MIC_START);
        render();
    }

    @Override protected void onSaveInstanceState(Bundle outState) {
        outState.putInt("currentPage", currentPage);
        super.onSaveInstanceState(outState);
    }

    @Override protected void onResume() {
        super.onResume();
        applyKeepScreen();

        handler.removeCallbacks(ticker); handler.post(ticker);
    }
    @Override protected void onPause() {
        handler.removeCallbacks(ticker);

        super.onPause();
    }
    @Override protected void onDestroy() { handler.removeCallbacks(ticker); super.onDestroy(); }

    /**
     * A tab draws its icon and label itself so all four labels share one baseline.
     * Mixing font glyphs with custom ReplacementSpan metrics made the microphone
     * label ride about 9px higher than the others.
     */
    private static final class NavItemView extends View {
        private final int index;
        private final String label;
        private final float density;
        private final Paint glyphPaint = new Paint(Paint.ANTI_ALIAS_FLAG);
        private final Paint labelPaint = new Paint(Paint.ANTI_ALIAS_FLAG);
        private int color = TEXT;
        private boolean active;

        NavItemView(Context context, int index, String label) {
            super(context);
            this.index = index;
            this.label = label;
            density = context.getResources().getDisplayMetrics().density;
            glyphPaint.setStyle(Paint.Style.STROKE);
            glyphPaint.setStrokeCap(Paint.Cap.ROUND);
            glyphPaint.setStrokeJoin(Paint.Join.ROUND);
            labelPaint.setTextAlign(Paint.Align.CENTER);
            labelPaint.setTextSize(12.5f * context.getResources().getDisplayMetrics().scaledDensity);
            labelPaint.setSubpixelText(true);
            setClickable(true);
            setFocusable(true);
            setContentDescription(label);
            setBackgroundColor(Color.TRANSPARENT);
            applyStyle();
        }

        void setNavState(boolean selected) {
            if (active == selected) return;
            active = selected;
            applyStyle();
            invalidate();
        }

        private void applyStyle() {
            color = active ? ACCENT : TEXT;
            labelPaint.setColor(color);
            labelPaint.setTypeface(Typeface.create("sans-serif", active ? Typeface.BOLD : Typeface.NORMAL));
        }

        private float dp(float value) { return value * density; }

        @Override protected void onDraw(Canvas canvas) {
            float cx = getWidth() * 0.5f;
            float iconCy = dp(20.5f);
            glyphPaint.setColor(color);
            glyphPaint.setAlpha(255);
            glyphPaint.setStrokeWidth(dp(1.95f));
            switch (index) {
                case 0: drawPlay(canvas, cx, iconCy); break;
                case 1: drawMicrophone(canvas, cx, iconCy); break;
                case 2: drawSliders(canvas, cx, iconCy); break;
                default: drawGear(canvas, cx, iconCy); break;
            }
            labelPaint.setColor(color);
            labelPaint.setAlpha(255);
            canvas.drawText(label, cx, dp(50f), labelPaint);
        }

        /** Right-pointing playback triangle, outlined to match the other line icons. */
        private void drawPlay(Canvas canvas, float cx, float cy) {
            float halfW = dp(7.535f), halfH = dp(8.7f);
            canvas.drawLine(cx - halfW, cy - halfH, cx - halfW, cy + halfH, glyphPaint);
            canvas.drawLine(cx - halfW, cy + halfH, cx + halfW, cy, glyphPaint);
            canvas.drawLine(cx + halfW, cy, cx - halfW, cy - halfH, glyphPaint);
        }

        private void drawMicrophone(Canvas canvas, float cx, float cy) {
            float w = dp(25f) * 0.83f, h = dp(25f) * 0.815f;
            float left = cx - w * 0.5f, top = cy - h * 0.505f;
            float capW = w * 0.34f;
            RectF capsule = new RectF(cx - capW * 0.5f, top + h * 0.07f, cx + capW * 0.5f, top + h * 0.60f);
            canvas.drawRoundRect(capsule, capW * 0.5f, capW * 0.5f, glyphPaint);
            RectF cradle = new RectF(left + w * 0.19f, top + h * 0.29f, left + w * 0.81f, top + h * 0.78f);
            canvas.drawArc(cradle, 0f, 180f, false, glyphPaint);
            canvas.drawLine(cx, cradle.bottom, cx, top + h * 0.94f, glyphPaint);
            canvas.drawLine(cx - w * 0.23f, top + h * 0.94f, cx + w * 0.23f, top + h * 0.94f, glyphPaint);
        }

        private void drawSliders(Canvas canvas, float cx, float cy) {
            float[] rows = new float[]{cy - dp(6.8f), cy, cy + dp(6.8f)};
            float[] knobs = new float[]{cx - dp(3.2f), cx + dp(3.0f), cx - dp(0.6f)};
            float radius = dp(2.0f), gap = dp(3.65f);
            for (int i = 0; i < rows.length; i++) {
                canvas.drawLine(cx - dp(8.8f), rows[i], knobs[i] - gap, rows[i], glyphPaint);
                canvas.drawLine(knobs[i] + gap, rows[i], cx + dp(8.8f), rows[i], glyphPaint);
                canvas.drawCircle(knobs[i], rows[i], radius, glyphPaint);
            }
        }

        private void drawGear(Canvas canvas, float cx, float cy) {
            canvas.drawCircle(cx, cy, dp(6.3f), glyphPaint);
            canvas.drawCircle(cx, cy, dp(2.15f), glyphPaint);
            for (int i = 0; i < 8; i++) {
                double angle = Math.PI * i / 4.0;
                float dx = (float) Math.cos(angle), dy = (float) Math.sin(angle);
                canvas.drawLine(cx + dx * dp(6.3f), cy + dy * dp(6.3f),
                        cx + dx * dp(9f), cy + dy * dp(9f), glyphPaint);
            }
        }
    }
    private TextView text(String s, int sp, int color, int style) {
        TextView v = new TextView(this); v.setText(s); v.setTextSize(sp); v.setTextColor(color); v.setTypeface(Typeface.create("sans-serif", style)); return v;
    }
    private Button button(String label, int bg, int fg) {
        Button b = new Button(this); b.setText(label); b.setTextSize(16); b.setTextColor(fg);
        b.setTypeface(Typeface.create("sans-serif", Typeface.BOLD)); b.setAllCaps(false); b.setGravity(Gravity.CENTER);
        b.setPadding(dp(8), 0, dp(8), 0); GradientDrawable g = new GradientDrawable(); g.setColor(bg); g.setCornerRadius(dp(23)); b.setBackground(ripple(g, systemDark ? 0x40FFFFFF : 0x281D1B20)); b.setStateListAnimator(null); return b;
    }
    private Drawable ripple(Drawable content, int color) { return new RippleDrawable(ColorStateList.valueOf(color), content, null); }
    private void add(LinearLayout parent, View child, int left, int top, int right, int bottom) {
        LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(-1, -2); lp.setMargins(dp(left), dp(top), dp(right), dp(bottom)); parent.addView(child, lp);
    }
    private int dp(float v) { return Math.round(v * getResources().getDisplayMetrics().density); }
}
