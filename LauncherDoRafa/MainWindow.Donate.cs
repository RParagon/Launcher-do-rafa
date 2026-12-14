using System.Net.Http.Json;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using QRCoder;

namespace LauncherDoRafa;

/// <summary>
/// A caixinha de Natal: um botão discreto lá em cima (o coração) que abre um Pix com o valor escolhido. Ninguém é
/// obrigado: não aparece sozinho, não tem aviso nem contagem. Só no Natal (dezembro até DonationUntil).
/// O Pix vem do servidor do launcher (/doar, pela API do Mercado Pago, com o token só lá): ele diz quando o pagamento
/// cai ("Recebido!"). Sem o servidor com a caixinha ligada, vale a chave Pix fixa do Config (DonationPixKey), se tiver.
/// Para quem é de fora: um link de doação (o servidor manda em /doar/ativo, "link" e "link_nome": Ko-fi, Stripe ou o que
/// for), que abre no navegador. Em português só aparece o Pix; nos outros idiomas, o link (sem link, o Pix).
/// O PayPal saiu em 14/12/2026: o launcher não fala mais com o /doar/paypal.
/// O cartão em dólar (o Stripe, servidor-online/cartao.py), quando o servidor tem: a pessoa escolhe o valor aqui e o
/// formulário do Stripe abre dentro do launcher (WebView2; sem ele, no navegador). O launcher espera o pagamento cair
/// (o mesmo /doar/status do Pix) e oferece o recado no mural. Fora do Brasil ele vem antes do link.
/// </summary>
public partial class MainWindow
{
    private static readonly decimal[] DonateValues = [5, 10, 20, 50];
    private decimal _donateValue = 10;
    private string _donatePayload = "";

    private bool _donateServer; // o servidor tem a caixinha ligada (o token do Mercado Pago lá)
    private int _donateReq;
    private string? _donateId;
    private string? _donatePaidId; // o Pix pago: dá direito a uma mensagem no mural

    // o servidor diz se tem Pix e o link de doação para quem é de fora (o valor é escolhido na página do link)
    private bool _donatePix, _donateMethodsKnown;
    private string? _donateLink;       // https://… (Ko-fi, Stripe…); null = sem link
    private string _donateLinkName = ""; // o nome no botão ("Ko-fi"); vazio = "DOAR"
    private bool _donateUseLink;
    private bool DonateLinkOk => _donateLink is not null;

    // o cartão em dólar (Stripe): o valor é escolhido aqui, o formulário do cartão é o do Stripe
    private static readonly decimal[] CardValues = [2, 5, 10, 20];
    private bool _donateCard, _donateUseCard;
    private decimal _cardValue = 5;
    private string _cardCurrency = "USD";
    private (decimal Value, string Id, string Url)? _cardOrder; // o pagamento já criado: o botão abre o mesmo de novo

    private bool DonateSeason =>
        DateTime.TryParse(_cfg.DonationUntil, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var until)
        // de novembro até o DonationUntil (antes só começava em 1º de dezembro: no fim de novembro o coração sumia)
        && (DateTime.Now.Month is 11 or 12 || DateTime.Now.Date <= until.Date && DateTime.Now.Year == until.Year);

    private bool DonateOn => DonateSeason && (_donateServer || _cfg.DonationPixKey.Trim().Length > 0);

    /// <summary>Pergunta ao servidor se a caixinha está ligada (uma vez, na abertura) e mostra o botão.</summary>
    private async Task CheckDonateAsync()
    {
        if (!DonateSeason) return;
        if (Online.Enabled(_cfg))
        {
            try
            {
                using var doc = await GitHub.Http.GetFromJsonAsync<JsonDocument>($"{_cfg.OnlineUrl.TrimEnd('/')}/doar/ativo", _cts.Token);
                if (doc is not null)
                {
                    var r = doc.RootElement;
                    _donateServer = r.TryGetProperty("ativo", out var a) && a.ValueKind == JsonValueKind.True;
                    // servidor antigo (só "ativo"): era só o Pix
                    _donatePix = r.TryGetProperty("pix", out var px) ? px.ValueKind == JsonValueKind.True : _donateServer;
                    _donateLink = r.TryGetProperty("link", out var lk) && lk.GetString() is { } link
                                  && link.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? link : null;
                    _donateLinkName = r.TryGetProperty("link_nome", out var ln) ? (ln.GetString() ?? "").Trim() : "";
                    if (_donateLinkName.Length > 24) _donateLinkName = _donateLinkName[..24];
                    _donateCard = r.TryGetProperty("cartao", out var ct) && ct.ValueKind == JsonValueKind.True;
                    if (r.TryGetProperty("moeda_cartao", out var mc) && mc.GetString() is { Length: 3 } cur) _cardCurrency = cur.ToUpperInvariant();
                    _donateMethodsKnown = true;
                }
            }
            catch { /* servidor fora: fica a chave fixa, se tiver */ }
        }
        // a resposta pode chegar fora da linha da tela (é chamada na abertura, antes de a janela aparecer): mexer no
        // botão de lá dava erro e o coração nunca aparecia
        Avalonia.Threading.Dispatcher.UIThread.Post(() => DonateBtn.IsVisible = DonateOn);
    }

    private void InitDonate()
    {
        DonateBtn.IsVisible = DonateOn;
        // pergunta ao servidor depois que a janela abriu (com a tela pronta), não no meio da montagem dela
        Opened += (_, _) => _ = CheckDonateAsync();
        DonateBtn.Click += (_, _) => OpenDonate();
        DonateCloseBtn.Click += (_, _) => { CloseCardPay(); DonateOverlay.IsVisible = false; _donateReq++; };
        DonateLinkBtn.Click += (_, _) => { if (_donateLink is { } url) OpenUrl(url); };
        DonateCardBtn.Click += async (_, _) => await CardAsync();
        DonateCardCloseBtn.Click += (_, _) => CloseCardPay();
        DonateSendBtn.Click += async (_, _) => await SendMuralAsync();
        DonateCopyBtn.Click += async (_, _) =>
        {
            if (Clipboard is { } cb && _donatePayload.Length > 0) await cb.SetTextAsync(_donatePayload);
            DonateCopyBtn.Content = Cap(T("✓ COPIADO"));
            await Task.Delay(2000);
            DonateCopyBtn.Content = T("Copiar Pix");
        };
    }

    private void OpenDonate()
    {
        // o aviso da caixinha (/doar/meta) pode ligar o servidor antes do /doar/ativo responder: aí é o Pix, como antes
        if (!_donateMethodsKnown) _donatePix = _donateServer;
        var pixOk = _donatePix || _cfg.DonationPixKey.Trim().Length > 0;
        // no Brasil (o launcher em português) só o Pix; nos outros idiomas o cartão (ou, sem ele, o link). Se o jeito
        // daquela pessoa estiver desligado no servidor, vale o outro (melhor do que a caixinha vazia)
        var cardOk = _donateCard && (Online.Enabled(_cfg) || PreviewMode);
        _donateUseCard = Tr.Lang == "pt" ? !pixOk && cardOk : cardOk;
        _donateUseLink = !_donateUseCard && (Tr.Lang == "pt" ? !pixOk && DonateLinkOk : DonateLinkOk);
        _cardOrder = null;
        DonateThanksPanel.IsVisible = false;
        BuildDonateAmounts();
        ShowDonate();
        DonateOverlay.IsVisible = true;
        _ = LoadMuralAsync();
        _ = ShowDonateRaisedAsync();
    }

    /// <summary>O mural: as últimas mensagens de quem fez um Pix pela caixinha (do servidor; o valor não aparece).</summary>
    private async Task LoadMuralAsync(IEnumerable<(string Nick, string Msg, double Ts)>? demo = null)
    {
        var items = demo?.ToList() ?? [];
        if (demo is null && _donateServer && Online.Enabled(_cfg))
        {
            try
            {
                using var doc = await GitHub.Http.GetFromJsonAsync<JsonDocument>($"{_cfg.OnlineUrl.TrimEnd('/')}/doar/mural", _cts.Token);
                if (doc is not null)
                    foreach (var m in doc.RootElement.GetProperty("mensagens").EnumerateArray())
                        items.Add((m.GetProperty("nick").GetString() ?? "", m.GetProperty("msg").GetString() ?? "", m.GetProperty("ts").GetDouble()));
            }
            catch { /* sem mural agora */ }
        }
        // maquete: só os nomes ("Quem ajudou: …"); os recados inteiros ficam no Mural da Comunidade
        var names = items.Select(m => m.Nick.Trim()).Where(n => n.Length > 0).Distinct().Take(4).ToList();
        DonateMural.Text = null;
        DonateMural.Inlines = new Avalonia.Controls.Documents.InlineCollection();
        if (names.Count == 0) { DonateMural.Inlines = null; DonateMural.Text = T("Ainda vazio. Que tal ser o primeiro?"); return; }
        DonateMural.Inlines.Add(new Avalonia.Controls.Documents.Run(T("Quem ajudou:") + " "));
        for (var k = 0; k < names.Count; k++)
        {
            if (k > 0) DonateMural.Inlines.Add(new Avalonia.Controls.Documents.Run(", "));
            DonateMural.Inlines.Add(new Avalonia.Controls.Documents.Run(names[k]) { FontWeight = Avalonia.Media.FontWeight.Bold, Foreground = Avalonia.Media.Brushes.White });
        }
    }

    /// <summary>O total da caixinha no cartão da esquerda (o mesmo do Mural): o valor grande, a meta e a barra.</summary>
    private async Task ShowDonateRaisedAsync()
    {
        if (_muralRaised is null) await LoadMuralRaisedAsync();
        if (_muralRaised is not { } raised || raised <= 0) { DonateRaisedRow.IsVisible = DonateBar.IsVisible = false; DonateIntro.IsVisible = true; return; }
        var money = Tr.Culture.Name.StartsWith("pt") ? new System.Globalization.CultureInfo("pt-BR") : Tr.Culture;
        DonateRaised.Text = "R$ " + raised.ToString(raised >= 100 ? "N0" : "N2", money);
        DonateGoal.Text = F("de R$ {0}", _muralGoal.ToString("N0", money));
        DonateBar.Value = Math.Clamp(raised * 100 / _muralGoal, 2, 100);
        DonateRaisedRow.IsVisible = DonateBar.IsVisible = true;
        DonateIntro.IsVisible = false;
    }

    private static string Ago(double ts)
    {
        var d = DateTimeOffset.UtcNow - DateTimeOffset.FromUnixTimeMilliseconds((long)(ts * 1000));
        return d.TotalMinutes < 60 ? F("há {0} min", Math.Max(1, (int)d.TotalMinutes))
            : d.TotalHours < 24 ? F("há {0} h", (int)d.TotalHours) : d.TotalDays < 2 ? T("ontem") : F("há {0} dias", (int)d.TotalDays);
    }

    /// <summary>DEIXAR NO MURAL: o servidor confere no Mercado Pago que este Pix foi pago antes de aceitar.</summary>
    private async Task SendMuralAsync()
    {
        if (_donatePaidId is null) return;
        var msg = (DonateMsg.Text ?? "").Trim();
        if (msg.Length < 2) { DonateSendNote.Text = T("Escreva uma mensagem."); return; }
        DonateSendBtn.IsEnabled = false;
        try
        {
            using var resp = await GitHub.Http.PostAsync($"{_cfg.OnlineUrl.TrimEnd('/')}/doar/mensagem",
                Json(new { id = _donatePaidId, apelido = (DonateNick.Text ?? "").Trim(), mensagem = msg }), _cts.Token);
            if (resp.IsSuccessStatusCode)
            {
                DonateSendNote.Text = T("✓ No mural! Valeu demais.");
                NavMuralBtn.IsVisible = true; // o MURAL do menu já mostra o recado
                _ = LoadMuralItemsAsync();
                DonateMsg.IsEnabled = DonateNick.IsEnabled = false;
                await LoadMuralAsync();
                return;
            }
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(_cts.Token));
            DonateSendNote.Text = doc.RootElement.TryGetProperty("erro", out var e) ? T(e.GetString() ?? "") : T("Não deu para mandar agora.");
        }
        catch { DonateSendNote.Text = T("Não deu para mandar agora."); }
        DonateSendBtn.IsEnabled = true;
    }

    private bool _donateOtherWired;

    private void BuildDonateAmounts()
    {
        DonateAmounts.Children.Clear();
        // pelo link, o valor é escolhido na página dele: some a escolha daqui
        DonateAmounts.IsVisible = DonateOther.IsVisible = !_donateUseLink;
        DonateIntro.Text = T(_donateUseLink ? "As doações ajudam a montar um PC para testar os ports de perto. A doação abre no navegador."
                                            : "As doações ajudam a montar um PC para testar os ports de perto. Escolha o valor:");
        var card = _donateUseCard;
        var current = card ? _cardValue : _donateValue;
        foreach (var v in card ? CardValues : DonateValues)
        {
            var b = new Button
            {
                Classes = { "donatesq" }, Margin = new Avalonia.Thickness(3), Height = 48, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
                HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Center, VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Center,
                Content = new TextBlock { Text = card ? CardMoney(v) : Money(v), FontFamily = new Avalonia.Media.FontFamily("avares://LauncherDoRafa/Assets/Fonts#Bebas Neue"), FontSize = 26, Margin = new Avalonia.Thickness(0, 3, 0, 0) },
            };
            b.Classes.Set("selected", v == current);
            b.Click += (_, _) =>
            {
                if (card) _cardValue = v; else _donateValue = v;
                BuildDonateAmounts();
                ShowDonate();
            };
            DonateAmounts.Children.Add(b);
        }
        // outro valor: digita e o QR muda na hora (a caixinha ao lado de "Quem ajudou")
        var other = DonateOther;
        other.Watermark = T("Outro");
        if (!_donateOtherWired)
        {
            _donateOtherWired = true;
            other.TextChanged += (_, _) =>
            {
                if (_donateUseLink) return;
                var cd = _donateUseCard;
                var t = (other.Text ?? "").Replace("R$", "").Replace("US$", "").Replace("$", "").Trim().Replace(',', '.');
                if (decimal.TryParse(t, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var v)
                    && v >= 1 && v <= (cd ? 500 : 10000))
                {
                    if (cd) _cardValue = Math.Round(v, 2); else _donateValue = Math.Round(v, 2);
                    foreach (var c in DonateAmounts.Children.OfType<Button>()) c.Classes.Set("selected", false);
                    ShowDonate();
                }
            };
        }
        other.Text = (card ? CardValues : DonateValues).Contains(current) ? "" : current.ToString("0.##", Tr.Culture);
    }

    private string CardMoney(decimal v) =>
        _cardCurrency == "USD" ? v.ToString("C" + (v % 1 == 0 ? "0" : "2"), System.Globalization.CultureInfo.GetCultureInfo("en-US"))
            : $"{_cardCurrency} {v.ToString(v % 1 == 0 ? "0" : "0.00", System.Globalization.CultureInfo.InvariantCulture)}";

    /// <summary>Mostra o Pix (QR), com o valor escolhido, o botão do cartão ou o do link de doação.</summary>
    private void ShowDonate()
    {
        DonatePixPanel.IsVisible = !_donateUseLink && !_donateUseCard;
        DonateLinkPanel.IsVisible = _donateUseLink;
        DonateCardPanel.IsVisible = _donateUseCard;
        if (!_donateUseLink && !_donateUseCard) { ShowDonateQr(); return; }
        _donateReq++; // para o Pix que estava sendo criado ou conferido
        _donateId = null;
        if (_donateUseCard)
        {
            DonateCardValue.Text = CardMoney(_cardValue);
            DonateCardBtn.IsEnabled = true;
            DonateCardBtn.Content = T(_cardOrder?.Value == _cardValue ? "ABRIR O PAGAMENTO DE NOVO" : "DOAR COM CARTÃO");
            DonateCardNote.Text = "";
            return;
        }
        DonateLinkBtn.Content = _donateLinkName.Length > 0 ? F("DOAR PELO {0}", _donateLinkName.ToUpper(Tr.Culture)) : T("DOAR");
        DonateLinkNote.Text = T("Abre a página de doação no navegador. Dá para pagar com cartão, em dólar.");
    }

    /// <summary>
    /// DOAR COM CARTÃO: o servidor cria o pagamento no Stripe e o formulário do cartão abre dentro do launcher (sem o
    /// WebView2, no navegador). O launcher confere a cada 5 s se caiu (o mesmo /doar/status do Pix). Clicar de novo com o
    /// mesmo valor reabre o mesmo pagamento.
    /// </summary>
    private async Task CardAsync()
    {
        if (PreviewMode) { OpenCardPay("about:blank"); return; }
        if (!Online.Enabled(_cfg)) return;
        var value = _cardValue;
        if (_cardOrder is { } open && open.Value == value) { OpenCardPay(open.Url); return; }
        var req = ++_donateReq;
        DonateCardBtn.IsEnabled = false;
        DonateCardNote.Text = T("Abrindo o pagamento…");
        try
        {
            using var resp = await GitHub.Http.PostAsync($"{_cfg.OnlineUrl.TrimEnd('/')}/doar/cartao", Json(new { valor = value }), _cts.Token);
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(_cts.Token));
            if (req != _donateReq) return;
            var r = doc.RootElement;
            if (resp.IsSuccessStatusCode && r.TryGetProperty("url", out var u) && u.GetString() is { } url
                && url.StartsWith(_cfg.OnlineUrl.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase)
                && r.TryGetProperty("id", out var idp) && idp.GetString() is { } id)
            {
                _cardOrder = (value, id, url);
                _donateId = id;
                OpenCardPay(url);
                DonateCardBtn.Content = T("ABRIR O PAGAMENTO DE NOVO");
                DonateCardNote.Text = T("Esperando o pagamento. Quando cair, aparece aqui.");
                DonateCardBtn.IsEnabled = true;
                _ = WatchDonationAsync(req, id);
                return;
            }
            DonateCardNote.Text = r.TryGetProperty("erro", out var e) && resp.StatusCode == System.Net.HttpStatusCode.TooManyRequests
                ? T(e.GetString() ?? "") : T("Não deu para abrir o pagamento agora. Tente de novo daqui a pouco.");
        }
        catch (OperationCanceledException) { return; }
        catch { if (req == _donateReq) DonateCardNote.Text = T("Não deu para abrir o pagamento agora. Tente de novo daqui a pouco."); }
        if (req == _donateReq) DonateCardBtn.IsEnabled = true;
    }

    /// <summary>
    /// O formulário do Stripe dentro do launcher, numa janelinha por cima da caixinha. Só o servidor do launcher e o
    /// Stripe abrem ali dentro; qualquer outro link (os termos do Stripe, o banco) vai para o navegador.
    /// </summary>
    private void OpenCardPay(string url)
    {
        if (!VideoPlayerHost.Available && !PreviewMode) { OpenUrl(url); return; }
        DonateCardHostBox.Content = null;
        DonateCardOverlay.IsVisible = true;
        if (PreviewMode) return;
        var server = new Uri(_cfg.OnlineUrl);
        var host = new VideoPlayerHost();
        host.CloseRequested += CloseCardPay;
        host.ExternalLink += OpenUrl;
        host.Open(url, u => u.Scheme == "https" && (u.Host.Equals(server.Host, StringComparison.OrdinalIgnoreCase)
                                                    || u.Host.Equals("stripe.com", StringComparison.OrdinalIgnoreCase)
                                                    || u.Host.EndsWith(".stripe.com", StringComparison.OrdinalIgnoreCase))
                             || u.Scheme == server.Scheme && u.Host.Equals(server.Host, StringComparison.OrdinalIgnoreCase));
        DonateCardHostBox.Content = host;
    }

    /// <summary>Fecha o formulário do cartão (o pagamento continua sendo conferido enquanto a caixinha estiver aberta).</summary>
    private void CloseCardPay()
    {
        DonateCardHostBox.Content = null; // fecha o WebView2
        DonateCardOverlay.IsVisible = false;
    }

    /// <summary>
    /// O corpo em JSON com o tamanho (Content-Length). O PostAsJsonAsync manda em pedaços (chunked), que o servidor
    /// antigo recusava ("pedido inválido"): era o "Não deu para gerar o Pix".
    /// </summary>
    private static StringContent Json(object body) =>
        new(JsonSerializer.Serialize(body), System.Text.Encoding.UTF8, "application/json");

    private static string Money(decimal v) => v.ToString("C" + (v % 1 == 0 ? "0" : "2"), System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));

    /// <summary>O Pix do valor escolhido: do servidor (Mercado Pago) ou, sem ele, da chave fixa.</summary>
    private async void ShowDonateQr()
    {
        var req = ++_donateReq;
        var value = _donateValue;
        DonateValue.Text = Money(value);
        DonateCopyBtn.IsEnabled = false;
        _donateId = null;
        if (_donateServer && Online.Enabled(_cfg) && !PreviewMode)
        {
            DonateQr.Opacity = 0.25;
            await Task.Delay(500); // digitando o valor: espera parar
            if (req != _donateReq) return;
            try
            {
                using var resp = await GitHub.Http.PostAsync($"{_cfg.OnlineUrl.TrimEnd('/')}/doar", Json(new { valor = value }), _cts.Token);
                using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(_cts.Token));
                if (req != _donateReq) return;
                if (resp.IsSuccessStatusCode && doc.RootElement.TryGetProperty("pix", out var pix) && pix.GetString() is { Length: > 0 } code)
                {
                    _donateId = doc.RootElement.GetProperty("id").GetString();
                    SetDonateQr(code);
                    _ = WatchDonationAsync(req, _donateId);
                    return;
                }
            }
            catch (OperationCanceledException) { return; }
            catch { /* abaixo: a chave fixa, se tiver */ }
            if (req != _donateReq) return;
        }
        if (_cfg.DonationPixKey.Trim().Length > 0) SetDonateQr(Pix.Payload(_cfg.DonationPixKey, _cfg.DonationName, _cfg.DonationCity, value));
        else { DonateQr.Source = null; DonateValue.Text = T("Não deu para gerar o Pix agora. Tente de novo daqui a pouco."); }
    }

    private void SetDonateQr(string payload)
    {
        _donatePayload = payload;
        DonateCopyBtn.IsEnabled = true;
        DonateQr.Opacity = 1;
        try
        {
            using var data = new QRCodeGenerator().CreateQrCode(payload, QRCodeGenerator.ECCLevel.M);
            var png = new PngByteQRCode(data).GetGraphic(8);
            using var ms = new MemoryStream(png);
            DonateQr.Source = new Bitmap(ms);
        }
        catch { DonateQr.Source = null; }
    }

    /// <summary>Com a caixinha aberta, confere a cada 5 s se o Pix caiu: aí agradece.</summary>
    private async Task WatchDonationAsync(int req, string? id)
    {
        if (id is null) return;
        for (var i = 0; i < 360 && req == _donateReq && DonateOverlay.IsVisible; i++)
        {
            await Task.Delay(5000);
            if (req != _donateReq || !DonateOverlay.IsVisible) return;
            try
            {
                using var doc = await GitHub.Http.GetFromJsonAsync<JsonDocument>(
                    $"{_cfg.OnlineUrl.TrimEnd('/')}/doar/status?id={Uri.EscapeDataString(id)}", _cts.Token);
                var st = doc?.RootElement.TryGetProperty("status", out var s) == true ? s.GetString() : null;
                if (st == "approved" && req == _donateReq)
                {
                    ShowDonateThanks(id);
                    return;
                }
                if (st == "cancelled" && req == _donateReq && _donateUseCard)
                {
                    _cardOrder = null;
                    CloseCardPay();
                    DonateCardBtn.Content = T("DOAR COM CARTÃO");
                    DonateCardNote.Text = T("O pagamento expirou. Nada foi cobrado.");
                    return;
                }
            }
            catch (OperationCanceledException) { return; }
            catch { /* tenta de novo */ }
        }
    }

    /// <summary>O Pix caiu: agradece e oferece o recado no mural.</summary>
    private void ShowDonateThanks(string id)
    {
        _donatePaidId = id;
        _cardOrder = null;
        CloseCardPay();
        DonatePixPanel.IsVisible = DonateLinkPanel.IsVisible = DonateCardPanel.IsVisible = false;
        DonateThanksPanel.IsVisible = true;
        DonateMsg.Text = DonateNick.Text = "";
        DonateMsg.IsEnabled = DonateNick.IsEnabled = DonateSendBtn.IsEnabled = true;
        DonateSendNote.Text = T("Links e palavrões saem sozinhos. O valor não aparece.");
    }

    /// <summary>Para as prévias: a caixinha com uma chave de exemplo.</summary>
    internal void DemoDonate(bool link = false, bool card = false)
    {
        if (link) { _donatePix = false; _donateMethodsKnown = true; _donateLink = "https://ko-fi.com/"; _donateLinkName = "Ko-fi"; }
        if (card) { _donatePix = false; _donateMethodsKnown = _donateCard = true; }
        _cfg.DonationPixKey = "123e4567-e12b-12d1-a456-426655440000";
        _cfg.DonationName = "Launcher do Rafa";
        _cfg.DonationCity = "Sao Paulo";
        DonateBtn.IsVisible = true;
        OpenDonate();
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        _ = LoadMuralAsync([("Juvitando", "Bora tropa! Launcher brabo demais, valeu Rafa!", now - 600), ("Anônimo", "Feliz Natal pra galera dos ports", now - 7200),
                            ("Marquinhos", "Rodando liso na minha 4060, tamo junto", now - 90000)]);
    }
}
