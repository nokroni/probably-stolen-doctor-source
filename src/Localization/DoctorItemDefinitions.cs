using System.Collections.Generic;

namespace ProbablyStolenDoctor
{
    internal static class DoctorItemDefinitions
    {
        // Keep the original lookup so saved English plates resolve the updated description.
        internal const string LicensePlateDescriptionLookup = "Display this plate from day two to receive patients. The licensing officer replaces a lost grade I plate. From grade II, ask the medical supplier.";

        private static readonly Dictionary<string,(string name,string description)> defaults =
            new Dictionary<string,(string name,string description)>();

        internal static void Register(string id,string name,string description) =>
            defaults[id] = (name,description);

        internal static bool TryGet(string id,out (string name,string description) definition)
        {
            definition = default;
            return id != null && defaults.TryGetValue(id,out definition);
        }

        // Old saves can contain the Chinese text that was shown when an item was created.
        // Recognize only the previous default for the same catalog entry.
        internal static readonly IReadOnlyDictionary<string,string> PreviousChineseByKey =
            new Dictionary<string,string>
            {
                ["guide_doctor_item_desc"] = "医疗舱的值班手册。看完可收进档案箱。",
                ["silva_archive_card_desc"] = "器材商捎回来的复写件，边角已经磨软。",
                ["s17_log_desc"] = "席尔瓦的 S-17 复写件缺失的那页夜班记录。",
                ["kit_rack_desc"] = "安装床旁器材的钢架。打开即可查看已装仪器。",
                ["kit_cabinet_desc"] = "用来收纳药品、血袋和诊疗耗材。放在店内任何可用的储物区，床旁都能取用。",
                ["kit_monitor_desc"] = "一台旧监护仪。可接心电导联、指夹探头和血压袖带。",
                ["kit_probe_desc"] = "接入监护仪后夹在指尖，可测血氧和脉率。",
                ["kit_aed_desc"] = "配有两片电极片的自动体外除颤器。按心律分析提示操作。",
                ["kit_manual_desc"] = "选择能量并充电。确认无人接触患者后再放电。",
                ["clinic5_license_desc"] = "从第 2 天起，展示执照牌才有患者上门。一级执照牌丢失可找审核员补办。二级起请找器材商。",
                ["clinic_supply_sow"] = "给水培机供电并加足水，种子会在过夜时生长。",
                ["clinic_supply_harvest"] = "放进搅拌机，再装一只空量筒接汁。",
                ["clinic_supply_tray_info"] = "装进床旁器材架，就能在床边准备给药。",
                ["clinic_supply_meter_info"] = "装进床旁器材架，就能测指尖血糖。",
                ["clinic_supply_syringe_info"] = "每用一份药包，消耗一支。",
                ["clinic_supply_broad_info"] = "密封抗感染药包，可用于对这种药物敏感的感染。",
                ["clinic_supply_gluco_info"] = "密封补糖包，供测出低血糖的病人使用。",
                ["clinic_supply_clear_info"] = "密封补液包，可用于支持循环。",
                ["clinic_supply_pulse_info"] = "密封药包，可辅助维持循环。",
                ["clinic_supply_bench_info"] = "放入精制好的提取物，选配方，可封装成两份药包。",
                ["clinic_chem_finished"] = "先检查这批提取物，合格后拿到无菌配制台封装。",
                ["doctor_ecg_cart_info"] = "装进床架，接上胸部导联。由监护仪供电。",
                ["doctor_art_line_info"] = "连接后先校零，即可连续测压。由监护仪供电。",
                ["doctor_infusion_pump_info"] = "接好管路后按设定速度输液。需要一块电池。",
                ["doctor_ventilator_info"] = "辅助呼吸，接上 M4 可查看呼气末二氧化碳。需要一块电池。",
                ["doctor_blood_station_info"] = "核对血袋后输血。需要一块电池。",
                ["doctor_ultrasound_info"] = "扫查可疑部位，寻找体表看不到的损伤。需要一块电池。",
                ["doctor_surgery_core_info"] = "选好修复部位后，由机器操作。留意病人的监护读数。需要一块电池。",
                ["doctor_bedside_lab_info"] = "在床边检查恢复期样本。需要一块电池。",
                ["doctor_second_bed_info"] = "配有一名护理员，在恢复期间照看病人。",
                ["doctor_sterile_kit_info"] = "内含一次机器辅助手术所需的无菌耗材。",
                ["story_patient_extra_018"] = "诊所制作的辅助制剂，用于计划性血管恢复观察。",
                ["story_patient_extra_020"] = "独立密封的舒痛片，可用于适合镇痛的伤口护理。",
                ["doctor_immune_regulator_info"] = "校准哨兵病植入装置。",
                ["heparin_pack_desc"] = "密封抗凝药包，用于符合条件的心脏处置。",
                ["rack_power_hub_description"] = "四个插槽给同架设备供电。每次用电在额定输出范围内，优先用超科技能源单元。超过额定值时，由有电的普通电池均摊，也可以装一个电流转换器备用。",
                ["compressor_item_description"] = "装好后可在胸部进行机械按压。需要能量电池或同架有电的医疗电源总站。",
                ["compound_epi_item_desc"] = "四级抢救用药。循环严重失常时，可短暂帮助维持血流。",
                ["compound_pressor_desc"] = "暂时托住偏低的血压。给药后要复查血压和心电。",
                ["compound_buffer_desc"] = "用于已经有记录的心律反复发作。用后血压可能会降。",
                ["core_cassette_desc"] = "手术机专用的单次耗材。确认异物位置后使用。",
                ["core_device_desc"] = "和通电的手术机一起装在架上。配合无菌接合件操作。",
            };

        // Later Chinese defaults that a newer description replaced in turn.
        internal static readonly IReadOnlyDictionary<string,string> RevisedChineseByKey =
            new Dictionary<string,string>
            {
                ["clinic_supply_pulse_info"] = "密封的药包，可以帮着维持循环。",
                ["clinic5_license_desc"] = "从第 2 天起，得把执照牌摆出来，才会有患者上门。一级执照牌要是丢了，可以找审核员补办。二级以上的，请去找器材商。",
            };
    }
}
