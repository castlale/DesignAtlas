#if DEBUG
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace DesignAtlas;

internal partial class ReaderWindow
{
    private async Task CheckMaterialSource(string output, Func<string, Button> action, Action<bool, string> require, string id)
    {
        Query.Text = "Motion";
        Index.SelectedItem = Index.Items.Cast<ReadingEntry>().Single(x => x.Id == "eagle/" + id);
        await Snapshot(output, "motion-first");
        require(example?.Browser?.Settings.IsScriptEnabled == true && showingEagleSample &&
            await example.Browser.ExecuteScriptAsync("document.documentElement.dataset.key==='motion-animate'") == "true",
            "Eagle opens the exact packaged motion effect before the source");
        var core = example!.Browser!;
        await core.ExecuteScriptAsync("document.querySelector('#reduce').click();document.querySelector('#toggle').click()");
        require(await core.ExecuteScriptAsync(
            "getComputedStyle(document.querySelector('#caption')).opacity==='1'&&!document.querySelector('#caption').inert") == "true",
            "motion control works in the local, restricted WebView");
        await Snapshot(output, "motion-caption");
        await Press(action("资料与源码"));
        await Settle();
        require(example == null && Current().Id == "eagle/" + id && Query.Text == "Motion" &&
            ReferenceEquals(FocusManager.GetFocusedElement(this), action("试用内置材料")),
            "effect returns to its own details under the original search");
        await Snapshot(output, "motion-details");
        var disclosure = Descendants<Expander>(Page).Single();
        disclosure.IsExpanded = true;
        await Settle();
        require(disclosure.Content is TextBox { IsReadOnly: true } t && t.Text.Contains("motion-animate"),
            "material source is read-only and created on demand");
        disclosure.IsExpanded = false;
        await Press(action("试用内置材料"));
        await Settle();
        require(example?.Browser?.Settings.IsScriptEnabled == true, "reopen material from source");
        await SendKey(Key.Escape);
        require(example == null && Current().Id == "eagle/" + id && Query.Text == "Motion",
            "Escape leaves the built-in material and restores source");
        Query.Clear();
        await Settle();
    }

    private async Task CheckExhibition(string output, Action<bool, string> require)
    {
        var article = reports.FirstOrDefault(r => r.Body.Contains("../../examples/florilegium/index.html"));
        if (article != null)
        {
            SelectShelf(Shelf.Studies, new Position("study/" + article.Id, "百合", ""));
            await Snapshot(output, "three-views");
            require(studyLinks.ContainsKey("study/florilegium") && studyLinks.ContainsKey("study/fare") &&
                studyLinks.ContainsKey("study/materials"), "the exhibition article points only to the three built-in examples");
            await Press(studyLinks["study/florilegium"]);
            await Settle();
            require(Current().Id == "study/florilegium" && ReturnBar.IsVisible, "open exhibit from current report");
            require(ReturnTitle.Text == article.Title, "return bar names the original article");
            await Snapshot(output, "exhibition-from-article");
            await SendKey(Key.Escape);
            require(Current().Id == "study/" + article.Id && Query.Text == "百合" && ReferenceEquals(
                FocusManager.GetFocusedElement(this),studyLinks["study/florilegium"]), "restore the report, query and exact trigger");
            var entry = studyLinks["study/materials"];
            entry.BringIntoView();
            await Settle();
            double position = Current().Offset;
            await Press(entry);
            await Settle();
            require(ReturnTitle.Text == article.Title && materialPicker != null, "bottom link goes to the material picker");
            await Press(ReturnButton);
            await Snapshot(output, "exhibition-return");
            require(Current().Id == "study/" + article.Id && Query.Text == "百合" &&
                Math.Abs(position - Current().Offset) <= 1 && ReferenceEquals(
                FocusManager.GetFocusedElement(this),studyLinks["study/materials"]),
                "return button keeps the paragraph, filter and second action in the article");
        }
        SelectShelf(Shelf.Studies, new Position("study/florilegium", "", ""));
        await Snapshot(output, "exhibition");
        var core = example!.Browser!;
        require(core.Settings.IsScriptEnabled && !core.Settings.IsWebMessageEnabled && !core.Settings.AreHostObjectsAllowed &&
            await core.ExecuteScriptAsync("document.documentElement.dataset.ready==='yes' && document.documentElement.dataset.host==='reader'")=="true",
            "offline exhibit opens without any host bridge");
        await core.ExecuteScriptAsync("""
            document.querySelector('[data-layout="poster"]').click();
            document.querySelector('#illustrations .next').click();
            document.querySelector('[for="slot-0-2"]').click();
            const count=document.querySelector('#people');
            count.value='3';count.dispatchEvent(new Event('change'));
            """);
        require(await core.ExecuteScriptAsync("""
            document.querySelector('#book').disabled && document.querySelector('#status').innerText.includes('周六') &&
            document.querySelector('#intro').innerText.includes('黄花')
            """)=="true","ineligible party clears the previous choice and the picture keeps its caption");
        await Snapshot(output,"exhibition-poster");
        await core.ExecuteScriptAsync("""
            document.querySelector('[data-layout="agenda"]').click();
            document.querySelector('[for="slot-1-2"]').click();
            document.querySelector('#book').click()
            """);
        async Task WaitForState(string condition)
        {
            for (int i=0;i<65;i++)
            {
                if (await core.ExecuteScriptAsync(condition)=="true") return;
                await Task.Delay(75);
            }
            throw new InvalidOperationException("Exhibit state was " + await core.ExecuteScriptAsync(
                "[document.activeElement.id,document.querySelector('#confirm').className,document.querySelector('#reserve').disabled,document.querySelector('#receipt').innerText,document.visibilityState]"));
        }
        await WaitForState("!document.querySelector('#reserve').disabled && document.querySelector('#confirm').classList.contains('show')");
        require(await core.ExecuteScriptAsync("""
            document.querySelector('#summary').innerText.includes('周日') &&
            document.querySelector('#summary').innerText.includes('二楼版画厅') &&
            !document.querySelector('#reserve').disabled
            """)=="true","Sunday appointment and meeting point reach the confirmation");
        await Snapshot(output,"exhibition-confirm");
        await core.ExecuteScriptAsync("document.querySelector('#reserve').click()");
        await WaitForState("document.activeElement.id==='receipt'");
        require(await core.ExecuteScriptAsync(
            "document.activeElement.id==='receipt' && document.querySelector('#receipt').textContent.includes('3 人')")=="true",
            "confirmation focuses the simulated receipt in WebView2");
        SelectShelf(Shelf.Studies,new Position("study/fare","",""));
        await Settle();
        core=example!.Browser!;
        require(core.Settings.IsScriptEnabled && await core.ExecuteScriptAsync("""
            document.querySelector('#qy-cycle').click();document.querySelector('#qy-storage').click();
            document.querySelector('#total').value==='¥ 35'
            """)=="true","fare calculator updates the total");
        SelectShelf(Shelf.Studies,new Position("study/materials","",""));
        await Settle();
        var picker=materialPicker!;
        require(picker.IsVisible && picker.Items.Count==13,"native material selector lists the complete edition");
        foreach (var sample in MaterialSheet.All)
        {
            picker.SelectedItem=sample;
            await Settle();
            core=example!.Browser!;
            var test=sample.Id switch
            {
                "lily" or "amaryllis" or "limodorum" or "rose" => "document.querySelector('#picture').naturalWidth>600",
                "noto-serif-sc" or "noto-sans-sc" or "fraunces" or "space-grotesk" => "!!document.querySelector('#weight')",
                "lucide" => "document.querySelectorAll('#glyphs svg').length===56",
                "radix-colors" => "document.querySelectorAll('#family option').length===31",
                "patternomaly" => "document.querySelectorAll('#patterns button').length===21",
                "motion-animate" => "!!document.querySelector('#toggle')",
                "vue-multiselect" => "!!document.querySelector('.multiselect')",
                _ => "false"
            };
            require(core.Settings.IsScriptEnabled && !core.Settings.IsWebMessageEnabled && !core.Settings.AreHostObjectsAllowed &&
                await core.ExecuteScriptAsync($"document.documentElement.dataset.key==='{sample.Id}' && "+
                    "document.documentElement.dataset.host==='reader' && document.documentElement.dataset.ready==='yes' && "+
                    "document.querySelector('#snippet').value.length>0 && "+test)=="true","material rendered with code " + sample.Id);
            if (sample.Id is "lily" or "lucide" or "vue-multiselect" or "patternomaly") await Snapshot(output,"material-"+sample.Id);
        }
        Query.Text="patternomaly";
        await Settle();
        require(currentMaterial?.Id=="patternomaly" && example?.Browser != null,"search lands on the matching specimen");
        Width=940;Height=610;
        await Snapshot(output,"material-small");
        Width=1296;Height=856;
        Query.Clear();
        picker.SelectedIndex=3;
        picker.SelectedIndex=9;
        picker.SelectedIndex=8;
        await Settle();
        require(currentMaterial?.Id=="lucide" && await example!.Browser!.ExecuteScriptAsync(
            "document.documentElement.dataset.key==='lucide'")=="true","rapid changes stop stale previews");
        Switch(Shelf.Daily);
        Switch(Shelf.Studies);
        await Settle();
        require(currentMaterial?.Id=="lucide" && materialPicker?.SelectedItem==currentMaterial,
            "restoring material shelf keeps the explicit choice");
    }

    private async Task CheckCompactMotion(string output, Action<bool, string> require, Action<string> note)
    {
        if (Index.SelectedItem is not ReadingEntry selection ||
            selection.Content is not EagleItem item || !item.Tags.Contains("Atlas Materials 01") ||
            example?.Browser is not { } web) return;
        var row = Index.ItemContainerGenerator.ContainerFromItem(selection) as ListBoxItem;
        var top = row?.TranslatePoint(default, Index).Y;
        var visible = top >= -1 && top + row?.ActualHeight <= Index.ActualHeight + 1;
        var metrics = await web.ExecuteScriptAsync("""
            [innerHeight,document.querySelector('#duration')?.getBoundingClientRect().bottom,
             document.querySelector('#reduce')?.getBoundingClientRect().bottom,
             document.querySelector('#companion')?.naturalWidth,document.documentElement.dataset.key]
            """);
        var controls = await web.ExecuteScriptAsync("""
            document.querySelector('#companion')?.naturalWidth > 600 &&
            ['toggle','duration','reduce'].every(id=>document.getElementById(id).getBoundingClientRect().bottom<=innerHeight) &&
            !document.querySelector('#snippet').value.includes('data:image/jpeg')
            """);
        note($"small window: selected Y={top} height={row?.ActualHeight} viewport={Index.ActualHeight} controls={metrics}");
        require(visible && controls == "true", "selected row, companion plate and timing controls fit the smallest window");
        Query.Text="动效";
        await Snapshot(output, "motion-search");
        require(Index.Items.Contains(selection) && ReferenceEquals(Index.SelectedItem, selection) &&
            selection.Caption.Contains("动效"), "the Chinese search finds the named animation without typing an English ID");
        await web.ExecuteScriptAsync("""
            const range=document.querySelector('#duration');
            range.value=940;range.dispatchEvent(new Event('input'));
            document.querySelector('#toggle').click()
            """);
        await Task.Delay(100);
        await web.ExecuteScriptAsync("""
            document.querySelector('#toggle').click();
            document.querySelector('#toggle').click();
            document.querySelector('#reduce').click();
            """);
        await Snapshot(output,"motion-compact-open");
        require(await web.ExecuteScriptAsync("""
            document.querySelector('#toggle').ariaExpanded==='true' &&
            document.querySelector('#durationout').textContent==='940 ms' &&
            getComputedStyle(document.querySelector('#caption')).opacity==='1' &&
            document.querySelector('#caption').getBoundingClientRect().bottom < document.querySelector('#duration').getBoundingClientRect().top &&
            document.querySelector('#caption').getBoundingClientRect().x > document.querySelector('#companion').getBoundingClientRect().right &&
            document.documentElement.scrollWidth<=document.documentElement.clientWidth+1
            """) == "true", "consecutive reversals, shorter motion and open caption work together at minimum size");
    }
}
#endif
