import {t} from './i18n';
interface Link {path:string;title:string;admin?:boolean}
export const sections:Link[]=[
 {path:'',title:t('ホーム')},{path:'orders',title:t('受注管理')},{path:'purchases',title:t('調達・発注')},
 {path:'partners',title:t('取引先')},{path:'production',title:t('製造・検査')},{path:'inventory',title:t('在庫管理')},
 {path:'movements',title:t('入出庫履歴')},{path:'items',title:t('品目管理')},{path:'warehouses',title:t('倉庫管理')},
 {path:'attendance',title:t('勤怠管理')},{path:'leave',title:t('休暇申請')},
 {path:'employees',title:t('社員管理'),admin:true},{path:'departments',title:t('部署管理'),admin:true},
 {path:'reports',title:t('月次レポート'),admin:true},{path:'accounts',title:t('アカウント管理')}
];
