#include <stdint.h>
#include <math.h>
#include <string.h>
#define M 8
typedef struct { double hp,e[3],w[3],ser,dm,wd,lv; int leb; } P;
static inline uint64_t nx(uint64_t *s){ uint64_t z=(*s+=0x9E3779B97F4A7C15ULL); z=(z^(z>>30))*0xBF58476D1CE4E5B9ULL; z=(z^(z>>27))*0x94D049BB133111EBULL; return z^(z>>31); }
static inline double u(uint64_t*s){ return (nx(s)>>11)*(1.0/9007199254740992.0); }
static const double Q[3]={.5,.75,.92}; static const double BAS[9]={0,0,5,10,11.5,14,16,17,18};
static double st(const P*p,const double*w){ double hp=p->hp>1?p->hp:1, s=p->ser>5?5:p->ser<-5?-5:p->ser; return w[0]*p->e[0]/(p->w[0]+1)+w[1]*p->e[1]/(p->w[1]+1)+w[2]*p->e[2]/(p->w[2]+1)+w[3]*s/5+w[4]*p->dm/(p->wd+.5)+w[5]*p->hp/100+w[6]*log(hp/50)+w[7]*p->lv; }
static void neu(P*p,int sieg,double d,int stage){ double s=sieg?1:-1; for(int q=0;q<3;q++){p->e[q]=p->e[q]*Q[q]+s;p->w[q]=p->w[q]*Q[q]+1;} p->ser=sieg?(p->ser>=0?p->ser+1:1):(p->ser<=0?p->ser-1:-1); if(!sieg){p->dm=p->dm*.7+(d-BAS[stage>8?8:stage])/3;p->wd=p->wd*.7+1;p->hp-=d;} else {p->dm*=.7;p->wd*=.7;} }
/* in: 8*11; W: 5*M; dmg: 7*21 quantiles by stage 2..8 ; out: 8*8 places ; auf: 2*8 places of player 0 given win/loss of first fight ; n1: counts */
void spiel(const double*in,int stage,int rnd,const double*W,const double*dmg,int n,uint64_t seed,double frisch,int moeg,double*out,double*auf,double*tod){
  static const int R[5]={1,2,3,5,6}; P a[8]; for(int i=0;i<8;i++){const double*x=in+i*12;a[i].leb=x[0]>0;a[i].hp=x[1];for(int q=0;q<3;q++){a[i].e[q]=x[2+q];a[i].w[q]=x[5+q];}a[i].ser=x[8];a[i].dm=x[9];a[i].wd=x[10];a[i].lv=x[11];}
  memset(out,0,64*8);memset(auf,0,18*8);memset(tod,0,8*8);
  for(int it=0;it<n;it++){ uint64_t s=seed+0x1000003ULL*it; nx(&s); P b[8];memcpy(b,a,sizeof a); int S=stage,r=0;while(r<5&&R[r]<rnd)r++; if(r==5){S++;r=0;} int nl=0;for(int i=0;i<8;i++)nl+=b[i].leb; int erst=1,sieg0=0,pl[8]={0};
    double ex[8]; for(int i=0;i<8;i++){double g=0;for(int k=0;k<12;k++)g+=u(&s);ex[i]=(g-6)*frisch;}
    for(int kk=0;kk<60&&nl>1;kk++){ int o[8],m=0;for(int i=0;i<8;i++)if(b[i].leb)o[m++]=i; for(int i=m-1;i>0;i--){int j=(int)(u(&s)*(i+1));int t=o[i];o[i]=o[j];o[j]=t;}
      if(erst&&b[0].leb&&moeg){int kn=0,kl[8];for(int i=1;i<8;i++)if((moeg>>i&1)&&b[i].leb)kl[kn++]=i;if(kn){int g=kl[(int)(u(&s)*kn)],p0=0,pg=0;for(int i=0;i<m;i++){if(o[i]==0)p0=i;}int q=p0^1; if(q>=m){int t=o[0];o[0]=o[p0];o[p0]=t;p0=0;q=1;} for(int i=0;i<m;i++)if(o[i]==g)pg=i; int t=o[q];o[q]=o[pg];o[pg]=t;}}
      int si=S<2?0:S>6?4:S-2; const double*w=W+si*M; const double*dq=dmg+(S>8?6:S-2)*21; double z[8];for(int i=0;i<m;i++)z[o[i]]=st(&b[o[i]],w)+ex[o[i]]; int win[8];double d[8]={0};
      for(int i=0;i<m;i+=2){ int x=o[i],y,geist=0; if(i+1<m)y=o[i+1]; else {y=o[(int)(u(&s)*(m-1))];geist=1;} int wx=u(&s)<1/(1+exp(z[y]-z[x])); double f=u(&s)*20;int f0=(int)f; double dd=floor(dq[f0]+(dq[f0+1]-dq[f0])*(f-f0)+.5); win[x]=wx; if(!wx)d[x]=dd; if(!geist){win[y]=!wx;if(wx)d[y]=dd;} }
      if(erst&&b[0].leb)sieg0=win[0]; int td[8],t=0;for(int i=0;i<m;i++){neu(&b[o[i]],win[o[i]],d[o[i]],S);if(b[o[i]].hp<=0){td[t++]=o[i];if(erst)tod[o[i]]++;}}
      for(int i=0;i<t;i++)for(int j=i+1;j<t;j++)if(b[td[j]].hp<b[td[i]].hp){int q=td[i];td[i]=td[j];td[j]=q;}
      for(int i=0;i<t;i++){b[td[i]].leb=0;pl[td[i]]=nl--; }
      erst=0; if(++r==5){r=0;S++;} }
    if(nl>0){ int rest=nl; for(int q=0;q<rest;q++){int bi=-1;for(int i=0;i<8;i++)if(b[i].leb&&(bi<0||b[i].hp>b[bi].hp))bi=i; b[bi].leb=0;pl[bi]=q+1;} }
    for(int i=0;i<8;i++)if(pl[i])out[i*8+pl[i]-1]++; if(pl[0]){auf[sieg0*9+pl[0]-1]++;auf[sieg0*9+8]++;} }
  for(int i=0;i<64;i++)out[i]/=n; for(int i=0;i<8;i++)tod[i]/=n; }
