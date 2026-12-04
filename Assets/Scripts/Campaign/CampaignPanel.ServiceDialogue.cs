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
        private Page attackPreviewFrom;
        private readonly int[] dialogueLines = new int[(int)ServiceRole.Shop + 1];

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
            if (serviceView == null)
                serviceView = Instantiate(servicePortrait, details.transform.parent, false);
            ((RectTransform)serviceView.transform).anchorMin = new Vector2(.035f, .25f);
            ((RectTransform)serviceView.transform).anchorMax = new Vector2(.965f, .84f);
            int index = (int)role;
            void Present() => serviceView.Present(dialogue, dialogueLines[index], () =>
            {
                dialogueLines[index] = (dialogueLines[index] + 1) % dialogue.LineCount;
                Present();
            });
            Present();
        }

        private Command AttackPreviewCommand() =>
            new(GameText.Get("depot.attackOpen", "Attack range preview"), () =>
            {
                attackPreviewFrom = page;
                Navigate(Page.AttackPreview);
            });
    }
}
