using AnimationEditor.MountAnimationCreator;
using Editors.Shared.Core.Common.BaseControl;
using Shared.Core.DevConfig;
using Shared.Core.Editors;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.Settings;

namespace Editors.RiderAnimationEditor.DevConfig
{
    internal class MountTool : IDeveloperConfiguration
    {
        private readonly IEditorManager _editorCreator;
        private readonly IPackFileService _packFileService;

        public MountTool(IEditorManager editorCreator, IPackFileService packFileService)
        {
            _editorCreator = editorCreator;
            _packFileService = packFileService;
        }


        public void OverrideSettings(ApplicationSettings currentSettings)
        {
            currentSettings.CurrentGame = Game.Warhammer3;
            currentSettings.ShowCAWemFiles = true;
        }

        public void OpenFileOnLoad()
        {
            CreateLionAndHu01b(_editorCreator, _packFileService);
        }

        static void CreateLionAndHu01b(IEditorManager creator, IPackFileService packfileService)
        {
            var riderInput = new AnimationToolInput()
            {
                Mesh = packfileService.FindFile(@"variantmeshes\variantmeshdefinitions\hef_princess_campaign_01.variantmeshdefinition")
            };

            var mountInput = new AnimationToolInput()
            {
                Mesh = packfileService.FindFile(@"variantmeshes\variantmeshdefinitions\hef_war_lion.variantmeshdefinition")
            };

            creator.Create(RiderAnimationEditorPlugin.MountToolEditor, x => (x as MountAnimationCreatorViewModel).SetDebugInputParameters(riderInput, mountInput));
        }
    }
}

/*  public static class MountAnimationCreator_Debug
  {
      public static void CreateDamselAndGrymgoreEditor(IEditorCreator creator, IEditorDatabase editorDatabase, PackFileService packfileService)
      {
          var editorView = editorDatabase.Create<MountAnimationCreatorViewModel>();

          editorView.MainInput = new AnimationToolInput()
          {
              Mesh = packfileService.FindFile(@"variantmeshes\variantmeshdefinitions\brt_damsel_campaign_01.variantmeshdefinition")
          };

          editorView.RefInput = new AnimationToolInput()
          {
              Mesh = packfileService.FindFile(@"variantmeshes\variantmeshdefinitions\lzd_carnosaur_grymloq.variantmeshdefinition")
          };

          creator.CreateEmptyEditor(editorView);
      }


      public static void CreateKarlAndSquigEditor(IEditorCreator creator, IEditorDatabase editorDatabase, PackFileService packfileService)
      {
          var editorView = editorDatabase.Create<MountAnimationCreatorViewModel>();

          editorView.MainInput = new AnimationToolInput()
          {
              Mesh = packfileService.FindFile(@"variantmeshes\variantmeshdefinitions\emp_ch_karl.variantmeshdefinition")
          };

          editorView.RefInput = new AnimationToolInput()
          {
              Mesh = packfileService.FindFile(@"variantmeshes\variantmeshdefinitions\grn_great_cave_squig.variantmeshdefinition")
          };

          creator.CreateEmptyEditor(editorView);
      }

      public static void CreateBroodHorrorEditor(IEditorCreator creator, IEditorDatabase editorDatabase, PackFileService packfileService)
      {
          var editorView = editorDatabase.Create<MountAnimationCreatorViewModel>();

          editorView.MainInput = new AnimationToolInput()
          {
              Mesh = packfileService.FindFile(@"variantmeshes\variantmeshdefinitions\skv_plague_priest.variantmeshdefinition")
          };

          editorView.RefInput = new AnimationToolInput()
          {
              Mesh = packfileService.FindFile(@"variantmeshes\variantmeshdefinitions\skv_brood_horror.variantmeshdefinition")
          };

          creator.CreateEmptyEditor(editorView);
      }

      public static void CreateLionAndHu01b(IEditorCreator creator, IEditorDatabase editorDatabase, PackFileService packfileService)
      {
          var editorView = editorDatabase.Create<MountAnimationCreatorViewModel>();

          editorView.MainInput = new AnimationToolInput()
          {
              Mesh = packfileService.FindFile(@"variantmeshes\variantmeshdefinitions\hef_princess_campaign_01.variantmeshdefinition")
          };

          editorView.RefInput = new AnimationToolInput()
          {
              Mesh = packfileService.FindFile(@"variantmeshes\variantmeshdefinitions\hef_war_lion.variantmeshdefinition")
          };

          creator.CreateEmptyEditor(editorView);
      }

      public static void CreateLionAndHu01c(IEditorCreator creator, IEditorDatabase editorDatabase, PackFileService packfileService)
      {
          var editorView = editorDatabase.Create<MountAnimationCreatorViewModel>();

          editorView.MainInput = new AnimationToolInput()
          {
              Mesh = packfileService.FindFile(@"variantmeshes\variantmeshdefinitions\chs_marauder_horsemen.variantmeshdefinition")
          };

          editorView.RefInput = new AnimationToolInput()
          {
              Mesh = packfileService.FindFile(@"variantmeshes\variantmeshdefinitions\hef_war_lion.variantmeshdefinition")
          };

          creator.CreateEmptyEditor(editorView);
      }

      public static void CreateRaptorAndHu01b(IEditorCreator creator, IEditorDatabase editorDatabase, PackFileService packfileService)
      {
          var editorView = editorDatabase.Create<MountAnimationCreatorViewModel>();

          editorView.MainInput = new AnimationToolInput()
          {
              Mesh = packfileService.FindFile(@"variantmeshes\variantmeshdefinitions\hef_princess_campaign_01.variantmeshdefinition")
          };

          editorView.RefInput = new AnimationToolInput()
          {
              Mesh = packfileService.FindFile(@"variantmeshes\variantmeshdefinitions\def_cold_one.variantmeshdefinition")
          };

          creator.CreateEmptyEditor(editorView);
      }

      public static void CreateRaptorAndHu01d(IEditorCreator creator, IEditorDatabase editorDatabase, PackFileService packfileService)
      {
          var editorView = editorDatabase.Create<MountAnimationCreatorViewModel>();

          editorView.MainInput = new AnimationToolInput()
          {
              Mesh = packfileService.FindFile(@"variantmeshes\variantmeshdefinitions\hef_archer_armoured.variantmeshdefinition"),
          };

          editorView.RefInput = new AnimationToolInput()
          {
              Mesh = packfileService.FindFile(@"variantmeshes\variantmeshdefinitions\def_cold_one.variantmeshdefinition"),
          };

          creator.CreateEmptyEditor(editorView);
      }

      public static void CreateRaptorAndHu02(IEditorCreator creator, IEditorDatabase editorDatabase, PackFileService packfileService)
      {
          var editorView = editorDatabase.Create<MountAnimationCreatorViewModel>();

          editorView.MainInput = new AnimationToolInput()
          {
              Mesh = packfileService.FindFile(@"variantmeshes\variantmeshdefinitions\grn_savage_orc_base.variantmeshdefinition"),
          };

          editorView.RefInput = new AnimationToolInput()
          {
              Mesh = packfileService.FindFile(@"variantmeshes\variantmeshdefinitions\def_cold_one.variantmeshdefinition"),
          };

          creator.CreateEmptyEditor(editorView);
      }


      public static void CreateRome2WolfRider(IEditorCreator creator, IEditorDatabase editorDatabase, PackFileService packfileService)
      {
          var editorView = editorDatabase.Create<MountAnimationCreatorViewModel>();

          editorView.MainInput = new AnimationToolInput()
          {
              Mesh = packfileService.FindFile(@"variantmeshes\_variantmodels\man\skin\barb_base_full.rigid_model_v2"),
              Animation = packfileService.FindFile(@"animations\rome2\riders\horse_rider\cycles\rider\horse_rider_walk.anim"),
          };

          editorView.RefInput = new AnimationToolInput()
          {
              Mesh = packfileService.FindFile(@"variantmeshes\wh_variantmodels\wf1\grn\grn_giant_wolf\grn_giant_wolf_1.rigid_model_v2"),
              Animation = packfileService.FindFile(@"animations\battle\wolf01\locomotion\wf1_walk_01.anim")
          };

          creator.CreateEmptyEditor(editorView);
      }

      public static void CreateRome2WolfRiderAttack(IEditorCreator creator, IEditorDatabase editorDatabase, PackFileService packfileService)
      {
          var editorView = editorDatabase.Create<MountAnimationCreatorViewModel>();

          editorView.MainInput = new AnimationToolInput()
          {
              Mesh = packfileService.FindFile(@"variantmeshes\_variantmodels\man\skin\barb_base_full.rigid_model_v2"),
              Animation = packfileService.FindFile(@"animations\rome2\riders\horse_rider\attack\rider\sws_rider_attack_01.anim"),
          };

          editorView.RefInput = new AnimationToolInput()
          {
              Mesh = packfileService.FindFile(@"variantmeshes\wh_variantmodels\wf1\grn\grn_giant_wolf\grn_giant_wolf_1.rigid_model_v2"),
              Animation = packfileService.FindFile(@"animations\battle\wolf01\attacks\wf1_attack_01.anim")
          };

          creator.CreateEmptyEditor(editorView);
      }


  }*/
