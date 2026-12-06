using System.Collections.Generic;
using Dandelion.Expedition;
using UnityEngine;

namespace Dandelion.Campaign
{
    public sealed partial class CampaignPanel
    {
        [SerializeField] private ServiceRoster serviceRoster;
        [SerializeField] private ServicePortraitPanel servicePortrait;
        private ServicePortraitPanel serviceView;
        private Page servicePage;
        private readonly int[] dialogueLines = new int[(int)ServiceRole.Shop + 1];
        private static readonly ServiceRole[] ReturnGuests = { ServiceRole.ReceivingClerk, ServiceRole.NightInspector };
        private ServiceDialogue returnGuest;
        private string returnGreetingKey;
        private int returnGuestLine = -1;
        private readonly List<int> remainingGuestLines = new();
        private bool ShowsReturnGuest => page == Page.Depot && returnGuest != null && progress is { HasDispatch: false };

        // 根據本次返回或放棄出勤所完成的結算，選擇訪客及開場台詞。
        private void SelectReturnGuest(string dispatchId)
        {
            if (dispatchId == null || progress?.settledDispatch != dispatchId ||
                progress.settlement == null || serviceRoster == null || servicePortrait == null)
                return;
            returnGuest = serviceRoster.Find(ReturnGuests[Random.Range(0, ReturnGuests.Length)]);
            if (returnGuest == null)
                return;
            returnGuestLine = -1;
            remainingGuestLines.Clear();
            string outcome = progress.settlement.result == ExpeditionResult.Evacuated ? "evacuated" : "defeated";
            returnGreetingKey = $"npc.{returnGuest.role}.return.{outcome}{Random.Range(1, 3)}";
        }

        private void PresentReturnGuest()
        {
            string line = returnGuestLine < 0
                ? GameText.Get(returnGreetingKey, returnGuest.Line(0)) : returnGuest.Line(returnGuestLine);
            PrepareServicePortrait();
            serviceView.Present(returnGuest.portrait, returnGuest.Speaker, line, AdvanceReturnGuest);
        }

        private void AdvanceReturnGuest()
        {
            if (remainingGuestLines.Count == 0)
                for (int index = 0; index < returnGuest.LineCount; index++)
                    remainingGuestLines.Add(index);
            int draw = Random.Range(0, remainingGuestLines.Count);
            returnGuestLine = remainingGuestLines[draw];
            remainingGuestLines.RemoveAt(draw);
            PresentReturnGuest();
        }

        private void OpenService(Page destination)
        {
            if (craftedGear != null || progress == null)
                return;
            if (progress.HasDispatch)
            {
                Navigate(Page.Depot);
                return;
            }

            servicePage = destination;
            Navigate(Page.Service);
        }

        private void RenderService()
        {
            var (role, name) = servicePage switch
            {
                Page.Departure => (ServiceRole.Dispatch, "Dispatcher"),
                Page.Warehouse => (ServiceRole.Warehouse, "Warehouse"),
                Page.Workshop => (ServiceRole.Workshop, "Workshop"),
                Page.Insurance => (ServiceRole.Insurance, "Insurance desk"),
                Page.Training => (ServiceRole.Training, "Training & storage"),
                _ => (ServiceRole.Shop, GameText.Get("shop.title", "Supply shop"))
            };
            Command Entry(string key, string label, Page destination) =>
                new(GameText.Get($"service.{key}", label), () => Navigate(destination));

            Command[] actions = servicePage switch
            {
                Page.Departure => new[]
                {
                    Entry("dispatch", "Dispatch", Page.Departure),
                    new Command("Change loadout", () => Navigate(Page.Warehouse)),
                    new Command(GameText.Get("depot.requestTool", "Request Holy Crowbar of Physics"),
                        () => Apply(CampaignRules.IssueBasicTool, "Basic tool issued."),
                        !progress.warehouse.Exists(item => item.kind == GearKind.BasicTool)),
                    Back()
                },
                Page.Warehouse => new[]
                {
                    Entry("warehouse", "Manage warehouse", Page.Warehouse), Back()
                },
                Page.Workshop => new[]
                {
                    new Command("Craft equipment", () => Navigate(Page.WorkshopBlueprints)),
                    new Command("製作消耗道具", () => Navigate(Page.WorkshopSupplies)),
                    new Command("Upgrade equipment", () => Navigate(Page.WorkshopUpgrade)), Back()
                },
                Page.Insurance => new[] { Entry("insurance", "View insurance", Page.Insurance), Back() },
                Page.Training => new[]
                {
                    Entry("training", "Ability training", Page.Training), Entry("expansion", "Slot expansion", Page.Expansion), Back()
                },
                _ => new[] { Entry("shop", "Browse goods", Page.Shop), Back() }
            };
            string summary = "";
            if (servicePage == Page.Departure)
            {
                ExpeditionLoadout loadout = progress.PrepareLoadout();
                summary = GameText.Get("service.loadout", "Equipped · {0} / {1} / {2}\nHP {3} · ATK {4} · DEF {5}",
                    loadout.weapon?.Label ?? GameText.Ui("Unarmed"), loadout.armor?.Label ?? GameText.Ui("Empty"),
                    loadout.charm?.Label ?? GameText.Ui("Empty"), loadout.MaxHealth, loadout.Attack, loadout.Defense);
            }
            Show(name, summary, actions);
            if (serviceRoster == null || servicePortrait == null)
                return;
            ServiceDialogue dialogue = serviceRoster.Find(role);
            if (dialogue == null)
                return;
            int index = (int)role;
            void Present() => PresentServicePortrait(dialogue, dialogueLines[index], () =>
            {
                dialogueLines[index] = (dialogueLines[index] + 1) % dialogue.LineCount;
                Present();
            });
            Present();
        }

        private void PresentServicePortrait(ServiceDialogue dialogue, int index, System.Action next)
        {
            PrepareServicePortrait();
            serviceView.Present(dialogue, index, next);
        }

        private void PrepareServicePortrait()
        {
            if (serviceView == null)
                serviceView = Instantiate(servicePortrait, details.transform.parent, false);
            ((RectTransform)serviceView.transform).anchorMin = new Vector2(.035f, .25f);
            ((RectTransform)serviceView.transform).anchorMax = new Vector2(.965f, .84f);
        }
    }
}
