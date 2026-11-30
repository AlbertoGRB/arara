// Tests for the Arara fork's known limits (021): passwords without a colon, in tables, in XML and
// in other languages; a request put off in other words; a microphone that sends no sound.
using Arara;
using static Arara.Connections;

static partial class Tests
{
    public static void APasswordSaidWithAVerbIsCleaned()
    {
        Equal("A senha é [removido]. Fim.", VaultBase.Clean("A senha é abc123. Fim."), "\"é\" where the colon would be");
        Equal("A senha do Wi-Fi do escritório é [removido]. Depois.", VaultBase.Clean("A senha do Wi-Fi do escritório é casa azul. Depois."), "with words between");
        Equal("A senha do banco era [removido].", VaultBase.Clean("A senha do banco era hunter2."), "in the past");
        Equal("Senha do banco é: [removido]", VaultBase.Clean("Senha do banco é: hunter2"), "a verb and a colon");
        Equal("My password is [removido].", VaultBase.Clean("My password is hunter2."), "in English");
        Equal("La contraseña es [removido].", VaultBase.Clean("La contraseña es hunter2."), "in Spanish");
        Equal("Le mot de passe est [removido].", VaultBase.Clean("Le mot de passe est hunter2."), "in French");
        Equal("Das Passwort ist [removido].", VaultBase.Clean("Das Passwort ist hunter2."), "in German");
        Equal("Mot de passe : [removido]", VaultBase.Clean("Mot de passe : hunter2"), "a French colon, with its space");
        Equal("MDP: [removido]", VaultBase.Clean("MDP: hunter2"), "the French short form");
        Equal("Kennwort: [removido]", VaultBase.Clean("Kennwort: hunter2"), "the other German word");
        Equal("A senha é\n[removido]\nFim.", VaultBase.Clean("A senha é\nhunter2\nFim."), "the verb ends the line: the value is below");
        Equal("A senha é:\n[removido]", VaultBase.Clean("A senha é:\nhunter2"), "a verb and a colon ending the line");
        Equal("密码是\n[removido]", VaultBase.Clean("密码是\nhunter2"), "a particle ending the line");
    }

    public static void APasswordInChineseJapaneseOrKoreanIsCleaned()
    {
        Equal("密码：[removido]。下一句。", VaultBase.Clean("密码：hunter2。下一句。"), "the full-width colon, up to the full stop");
        Equal("密码是[removido]。", VaultBase.Clean("密码是hunter2。"), "\"是\" where the colon would be");
        Equal("パスワードは[removido]。", VaultBase.Clean("パスワードはhunter2です。"), "Japanese, with its particle");
        Equal("パスワード：[removido]", VaultBase.Clean("パスワード：hunter2"), "Japanese, with a colon");
        Equal("비밀번호는 [removido].", VaultBase.Clean("비밀번호는 hunter2."), "Korean, with its particle");
        Equal("비밀번호: [removido]", VaultBase.Clean("비밀번호: hunter2"), "Korean, with a colon");
        Equal("密码：\n[removido]", VaultBase.Clean("密码：\nhunter2"), "the line under a full-width colon");
        Equal("密码＝[removido]", VaultBase.Clean("密码＝hunter2"), "a full-width equals sign");
        const string work = "我们用암호화 AES-256。数据库用 PostgreSQL。";
        Equal(work, VaultBase.Clean(work), "encryption (암호화) isn't a password");
    }

    public static void APasswordInATableIsCleaned()
    {
        Equal("| Serviço | Usuário | Senha |\n|---|---|---|\n| Gmail | alberto | [removido] |\n| GitHub | alb | [removido] |",
            VaultBase.Clean("| Serviço | Usuário | Senha |\n|---|---|---|\n| Gmail | alberto | hunter2 |\n| GitHub | alb | abc123 |"),
            "the password column, and the others stay");
        Equal("| Campo | Valor |\n|:--|:--|\n| Usuário | alberto |\n| Senha | [removido] |",
            VaultBase.Clean("| Campo | Valor |\n|:--|:--|\n| Usuário | alberto |\n| Senha | hunter2 |"),
            "a row that names the password");
        Equal("> | Conta | Password |\n> | --- | --- |\n> | AWS | [removido] |",
            VaultBase.Clean("> | Conta | Password |\n> | --- | --- |\n> | AWS | hunter2 |"), "in a callout");
        Equal("| Senha | [removido] |\n| Usuário | alberto |", VaultBase.Clean("| Senha | hunter2 |\n| Usuário | alberto |"), "a table with no header");
        Equal("| Senha |  |\n|---|---|\n|  | x |", VaultBase.Clean("| Senha |  |\n|---|---|\n|  | x |"), "an empty cell stays empty");
        const string work = "| Etapa | Tempo |\n|---|---|\n| Build | 2 min |\n\nDepois:\n---\nFim.";
        Equal(work, VaultBase.Clean(work), "a table with no password, and a rule, stay");
    }

    public static void APasswordInXmlIsCleaned()
    {
        Equal("<config><password>[removido]</password><user>alb</user></config>",
            VaultBase.Clean("<config><password>hunter2</password><user>alb</user></config>"), "the element's value");
        Equal("<senha>[removido]</senha>", VaultBase.Clean("<senha><![CDATA[hunter2]]></senha>"), "in CDATA");
        Equal("<DbPassword>[removido]</DbPassword>", VaultBase.Clean("<DbPassword>hunter2</DbPassword>"), "glued to a name");
        Check(!VaultBase.Clean("<DbPassword encrypted=\"false\">hunter2</DbPassword>").Contains("hunter2"), "with an attribute");
        Equal("<add>\n  <senha>[removido]</senha>\n</add>", VaultBase.Clean("<add>\n  <senha>\n    hunter2\n  </senha>\n</add>"), "over lines");
        Check(!VaultBase.Clean("<add key=\"DbPassword\" value=\"hunter2\" />").Contains("hunter2"), "an attribute after the word");
        const string work = "<project><name>Agenda</name><version>10.0</version></project>";
        Equal(work, VaultBase.Clean(work), "XML with no password stays");
    }

    public static void AVerbFarFromThePasswordStays()
    {
        const string work = "Fiz a tela de troca de senha, que foi usada por 40 clínicas. A secretária é Ana. " +
            "O sistema é rápido. Ele desenha é bem. Resenha é boa.";
        Equal(work, VaultBase.Clean(work), "past a comma, a secretary, drawing, a review: the sentence stays");
    }

    public static void AHugeLineOfPasswordsStaysFast()
    {
        var line = string.Concat(Enumerable.Repeat("senha: a. ", 20000));
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var c = VaultBase.Clean(line);
        Check(clock.ElapsedMilliseconds < 2000, $"20 000 labels on one line: {clock.ElapsedMilliseconds} ms");
        Check(!c.Contains(": a."), "and every value is gone");
        var verbs = string.Concat(Enumerable.Repeat("a senha é b. ", 20000));
        clock.Restart();
        c = VaultBase.Clean(verbs);
        Check(clock.ElapsedMilliseconds < 2000, $"20 000 verbs on one line: {clock.ElapsedMilliseconds} ms");
        Check(!c.Contains("é b."), "and every value is gone");
        var tags = string.Concat(Enumerable.Repeat("senha: <b> ", 20000));
        clock.Restart();
        VaultBase.Clean(tags);
        Check(clock.ElapsedMilliseconds < 2000, $"20 000 labels with formatting after: {clock.ElapsedMilliseconds} ms");
    }

    public static void ARequestPutOffInOtherWordsIsntTheWordNow()
    {
        foreach (var line in new[]
        {
            "Maria, pode responder depois.", "Maria, pode responder depois?", "Maria, me conta amanhã.", "Maria, explica isso depois.",
            "Maria, tell us more later.", "Maria, can you answer that later?", "Maria, can you tell me tomorrow?", "Maria, show me next time.",
            "Maria, one second.", "Maria, só um minuto, já te respondo.", "Maria, um momento.", "Maria, just a sec!", "Maria, hold that thought.",
            "Maria, hold on, what was the question?", "Maria, segura aí que eu já volto.", "Maria, deixa isso pra depois.",
            "Maria, we'll come back to you, ok?", "Maria, I'll get back to that, can you wait?", "Maria, já volto com você, tá?",
            "Maria, você poderia detalhar isso em outro momento?", "Maria, pode mandar mais tarde?", "Maria, share it offline?",
            "Maria, explain it at the end?", "Maria, comenta isso no final?", "Maria, pode mostrar semana que vem?",
        })
            Equal(null, MeetingPeople.Addressed(line, People013), $"put off: {line}");
        foreach (var line in new[]
        {
            "Maria, pode responder agora?", "Maria, conta mais sobre o projeto.", "Maria, one more question: what's your stack?",
            "Maria, a second question: how did you test it?", "Maria, what do you think? We'll come back to that later.",
            "Maria, explica como funciona o cache.", "Maria, tell us about the migration, the details can come later.",
        })
            Equal("Maria Silva", MeetingPeople.Addressed(line, People013), $"a request now: {line}");
    }

    public static void AMicThatSendsNothingIsSaid()
    {
        Check(MicCheck.Dead(2.0, 0, 16000), "held 2 s, nothing came");
        Check(MicCheck.Dead(1.0, 3000, 16000), "held 1 s, under a quarter came");
        Check(!MicCheck.Dead(2.0, 16000, 16000), "half came: the mic works, it opened late");
        Check(!MicCheck.Dead(0.4, 0, 16000), "a tap is a tap");
        Equal("O microfone Fone GK71 não mandou som. Reconecte o fone ou escolha outro em Configurações › Interpretação.", MicCheck.Said("Fone GK71"), "with its name and where to choose another");
        Equal("O microfone não mandou som. Reconecte o fone ou escolha outro em Configurações › Interpretação.", MicCheck.Said(null), "without a name");
    }

    public static void AMicQuietForSecondsIsDead()
    {
        long now = 1000;
        var w = new MicWatch(() => now);
        Check(!w.Dead, "just opened");
        now = 3900;
        Check(!w.Dead, "under 3 s");
        now = 4000;
        Check(w.Dead, "3 s with no packet");
        w.Packet();
        Check(!w.Dead, "a packet brings it back");
        now = 7000;
        Check(w.Dead, "and quiet again");
    }

    public static void TheCallLineSaysMyVoiceDoesntReachTheCall()
    {
        Equal(new LiveStatus.Line(State.Fail, "Sua voz não chega à chamada: o microfone não manda som"),
            LiveStatus.Of(["Discord"], 0, 60, false, null, "o microfone não manda som"), "the mic in the cable is quiet");
        Equal(State.Fail, LiveStatus.Of(["Chrome (navegador)"], 0, 60, false, "O Chrome largou o microfone · termina em 17 s", "o microfone parou de responder").State,
            "before the meeting's ending");
        Equal("O som do PC foi para o CABLE Input: você não ouve a chamada", LiveStatus.Of(["Discord"], 0, 60, true, null, "o microfone não abriu").Text,
            "not hearing the call says first");
        Equal(State.Ok, LiveStatus.Of(["Discord"], 0, 60, false, null, null).State, "no problem, no line");
    }
}
