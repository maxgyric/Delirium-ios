// A little smoke solver (semi-Lagrangian + MacCormack, vorticity, Jacobi) for the dust and smoke of Fx: a burst in the
// air (kind 0) or a jet off a surface (kind 1), rendered to 64 frames as six-way lightmaps (how bright each pixel is
// lit from the right, left, above, below, the eye, behind), alpha, and how each pixel moves to the next frame.
//   gcc -O3 -march=native -ffast-math -fopenmp dustsim.c -lm -o dustsim && ./dustsim kind seed out.bin
#include <math.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#define N 128
#define F 64
#define I(x,y,z) ((z)*N*N+(y)*N+(x))
typedef float *G;
static G mk(void){ return (G)calloc(N*N*N,sizeof(float)); }
static inline float cl(float a,float l,float h){ return a<l?l:a>h?h:a; }
static unsigned rs; static float rf(void){ rs=rs*1664525u+1013904223u; return (rs>>8)/16777216.f; }
static float hsh(int x,int y,int z){ unsigned h=x*374761393u+y*668265263u+z*2147483647u+rs*0u; h=(h^(h>>13))*1274126177u; h^=h>>16; return (h&0xffffff)/16777216.f; }
static float ns(float x,float y,float z){ int X=floorf(x),Y=floorf(y),Z=floorf(z); x-=X;y-=Y;z-=Z; x=x*x*(3-2*x);y=y*y*(3-2*y);z=z*z*(3-2*z); float r=0; for(int i=0;i<8;i++) r+=hsh(X+(i&1),Y+(i>>1&1),Z+(i>>2))*((i&1)?x:1-x)*((i>>1&1)?y:1-y)*((i>>2)?z:1-z); return r; }
static float fbm(float x,float y,float z){ return ns(x,y,z)*.5f+ns(x*2.1f+7,y*2.1f+3,z*2.1f)*.28f+ns(x*4.3f+1,y*4.3f,z*4.3f+9)*.15f+ns(x*8.7f,y*8.7f+5,z*8.7f)*.07f; }
static inline float smp(G g,float x,float y,float z){ x=cl(x,0,N-1.001f);y=cl(y,0,N-1.001f);z=cl(z,0,N-1.001f); int X=x,Y=y,Z=z; x-=X;y-=Y;z-=Z; float*p=g+I(X,Y,Z);
 float a=p[0]+(p[1]-p[0])*x,b=p[N]+(p[N+1]-p[N])*x; p+=N*N; float c=p[0]+(p[1]-p[0])*x,d=p[N]+(p[N+1]-p[N])*x; a+=(b-a)*y; c+=(d-c)*y; return a+(c-a)*z; }
static G u,v,w,t1,t2,d,q,pr,p2,dv,cx,cy,cz,cm;
static void adv(G g,float dt,int sharp){
 #pragma omp parallel for
 for(int z=0;z<N;z++)for(int y=0;y<N;y++)for(int x=0;x<N;x++){ int i=I(x,y,z); t1[i]=smp(g,x-dt*u[i],y-dt*v[i],z-dt*w[i]); }
 if(sharp){
 #pragma omp parallel for
 for(int z=0;z<N;z++)for(int y=0;y<N;y++)for(int x=0;x<N;x++){ int i=I(x,y,z); float b=smp(t1,x+dt*u[i],y+dt*v[i],z+dt*w[i]); float X=cl(x-dt*u[i],0,N-1.001f),Y=cl(y-dt*v[i],0,N-1.001f),Z=cl(z-dt*w[i],0,N-1.001f); float r=t1[i]+.5f*(g[i]-b),lo=1e9,hi=-1e9; float*p=g+I((int)X,(int)Y,(int)Z); for(int k=0;k<8;k++){ float s=p[(k&1)+(k>>1&1)*N+(k>>2)*N*N]; if(s<lo)lo=s; if(s>hi)hi=s; } t2[i]=cl(r,lo,hi); }
 memcpy(g,t2,N*N*N*4);} else memcpy(g,t1,N*N*N*4); }
static G bumpy; // (where it swells more: heads billow out of it)
static float grow; // how fast it swells where there is smoke
static void calm(G g,float k){ // (a little thickness: no grain a cell wide)
 #pragma omp parallel for
 for(int z=1;z<N-1;z++)for(int y=1;y<N-1;y++)for(int x=1;x<N-1;x++){ int i=I(x,y,z); t1[i]=g[i]+k*(g[i-1]+g[i+1]+g[i-N]+g[i+N]+g[i-N*N]+g[i+N*N]-6*g[i]); }
 #pragma omp parallel for
 for(int z=1;z<N-1;z++)for(int y=1;y<N-1;y++) memcpy(g+I(1,y,z),t1+I(1,y,z),(N-2)*4); }
static void project(int floor){
 #pragma omp parallel for
 for(int z=1;z<N-1;z++)for(int y=1;y<N-1;y++)for(int x=1;x<N-1;x++){ int i=I(x,y,z); dv[i]=.5f*(u[i+1]-u[i-1]+v[i+N]-v[i-N]+w[i+N*N]-w[i-N*N])-grow*cl(d[i]*3,0,1)*bumpy[i]; }
 for(int k=0;k<44;k++){
 #pragma omp parallel for
 for(int z=1;z<N-1;z++){ if(floor) for(int x=1;x<N-1;x++) pr[I(x,0,z)]=pr[I(x,1,z)]; for(int y=1;y<N-1;y++)for(int x=1;x<N-1;x++){ int i=I(x,y,z); p2[i]=(pr[i-1]+pr[i+1]+pr[i-N]+pr[i+N]+pr[i-N*N]+pr[i+N*N]-dv[i])*(1/6.f); } }
 G s=pr;pr=p2;p2=s; }
 #pragma omp parallel for
 for(int z=1;z<N-1;z++)for(int y=1;y<N-1;y++)for(int x=1;x<N-1;x++){ int i=I(x,y,z); u[i]-=.5f*(pr[i+1]-pr[i-1]); v[i]-=.5f*(pr[i+N]-pr[i-N]); w[i]-=.5f*(pr[i+N*N]-pr[i-N*N]); if(floor&&y<=2) v[i]=fmaxf(v[i],0); } }
static void curl(float e){
 #pragma omp parallel for
 for(int z=1;z<N-1;z++)for(int y=1;y<N-1;y++)for(int x=1;x<N-1;x++){ int i=I(x,y,z); cx[i]=.5f*(w[i+N]-w[i-N]-v[i+N*N]+v[i-N*N]); cy[i]=.5f*(u[i+N*N]-u[i-N*N]-w[i+1]+w[i-1]); cz[i]=.5f*(v[i+1]-v[i-1]-u[i+N]+u[i-N]); cm[i]=sqrtf(cx[i]*cx[i]+cy[i]*cy[i]+cz[i]*cz[i]); }
 #pragma omp parallel for
 for(int z=2;z<N-2;z++)for(int y=2;y<N-2;y++)for(int x=2;x<N-2;x++){ int i=I(x,y,z); float a=cm[i+1]-cm[i-1],b=cm[i+N]-cm[i-N],c=cm[i+N*N]-cm[i-N*N],l=e/(sqrtf(a*a+b*b+c*c)+1e-5f); a*=l;b*=l;c*=l; u[i]+=b*cz[i]-c*cy[i]; v[i]+=c*cx[i]-a*cz[i]; w[i]+=a*cy[i]-b*cx[i]; } }
int main(int c,char**a){ int kind=atoi(a[1]); rs=atoi(a[2])*7919+13; float ox=rf()*90,oy=rf()*90,oz=rf()*90; FILE*f=fopen(a[3],"wb");
 u=mk();v=mk();w=mk();t1=mk();t2=mk();d=mk();q=mk();pr=mk();p2=mk();dv=mk();cx=mk();cy=mk();cz=mk();cm=mk(); G L[6]; for(int i=0;i<6;i++)L[i]=mk();
 float C=N/2.f; float dirx[7],diry[7],dirz[7],dl[7]; for(int k=0;k<7;k++){ float th=rf()*6.283f,cz_=kind?.25f+.75f*rf():rf()*2-1,s=sqrtf(1-cz_*cz_); dirx[k]=cosf(th)*s;diry[k]=cz_;dirz[k]=sinf(th)*s;dl[k]=.7f+.6f*rf(); }
 if(!kind) for(int z=0;z<N;z++)for(int y=0;y<N;y++)for(int x=0;x<N;x++){ float X=(x-C)/N,Y=(y-C)/N,Z=(z-C)/N,r=sqrtf(X*X+Y*Y+Z*Z)+1e-6f; float n=fbm(X*9+ox,Y*9+oy,Z*9+oz); float R=.105f; for(int k=0;k<7;k++){ float g=(X*dirx[k]+Y*diry[k]+Z*dirz[k])/r; if(g>.6f) R+=(g-.6f)*.13f*dl[k]; } float s=cl((R*(.62f+.76f*n)-r)/.022f,0,1); int i=I(x,y,z); d[i]=s*(.6f+.8f*n); float sp=s*1.5f*cl(r/.05f,0,1)*(.45f+1.1f*fbm(X*6+oz,Y*6+ox,Z*6)); u[i]=X/r*sp; v[i]=Y/r*sp; w[i]=Z/r*sp; }
 // big slow swirls to stir it (the curl of a noise)
 G ex=mk(),ey=mk(),ez=mk(); { float S=6.5f/N,h=.35f;
 #pragma omp parallel for
 for(int z=0;z<N;z++)for(int y=0;y<N;y++)for(int x=0;x<N;x++){ float X=x*S+ox,Y=y*S+oy,Z=z*S+oz; int i=I(x,y,z);
#define P1(a,b,c) (ns(a,b,c)+.45f*ns((a)*2.3f,(b)*2.3f,(c)*2.3f))
#define P2(a,b,c) P1((a)+31,(b)+17,(c)+5)
#define P3(a,b,c) P1((a)+7,(b)+53,(c)+29)
 ex[i]=(P3(X,Y+h,Z)-P3(X,Y-h,Z)-P2(X,Y,Z+h)+P2(X,Y,Z-h)); ey[i]=(P1(X,Y,Z+h)-P1(X,Y,Z-h)-P3(X+h,Y,Z)+P3(X-h,Y,Z)); ez[i]=(P2(X+h,Y,Z)-P2(X-h,Y,Z)-P1(X,Y+h,Z)+P1(X,Y-h,Z)); } }
 bumpy=mk(); for(int z=0;z<N;z++)for(int y=0;y<N;y++)for(int x=0;x<N;x++){ float X=(x-C)/N,Y=(y-(kind?0:C))/N,Z=(z-C)/N,R=sqrtf(X*X+Y*Y+Z*Z)+.03f; float n=ns(X/R*2.6f+ox,Y/R*2.6f+oy,Z/R*2.6f+oz)*.6f+ns(X/R*6+oy,Y/R*6+oz,Z/R*6+R*5+ox)*.4f; n=cl((n-.28f)/.44f,0,1); bumpy[I(x,y,z)]=.15f+1.75f*n*n; }
 float*img=malloc(N*N*9*4); int sub=4;
 for(int fr=0;fr<F;fr++){ float T=fr/(float)F;
  for(int s=0;s<sub;s++){ float tt=fr+s/(float)sub; float dt=1.f/sub*(kind?1.f:1.f);
   if(kind&&tt<7){ float pw=1-tt/7; for(int z=0;z<N;z++)for(int y=1;y<16;y++)for(int x=0;x<N;x++){ float X=(x-C)/N,Y=y/(float)N,Z=(z-C)/N,r=sqrtf(X*X+Z*Z); float n=fbm(X*16+ox,Y*16+oy-tt*.35f,Z*16+oz); float e=cl((.052f*(.5f+n)-r)/.018f,0,1)*(1-Y/.125f); if(e<=0)continue; int i=I(x,y,z); d[i]=fmaxf(d[i],e*(.75f+.7f*n)*(.35f+pw)); float k=0; for(int j=0;j<7;j++){ float g=(X*dirx[j]+.05f*diry[j]+Z*dirz[j])/(sqrtf(r*r+.0025f)); if(g>.72f)k+=(g-.72f)*3.6f*dl[j]*dl[j]; } float sp=(12.5f*pw*pw+.8f)*(.18f+1.0f*k*(.35f+1.3f*n)); v[i]=sp; u[i]=X/.05f*sp*.62f; w[i]=Z/.05f*sp*.62f; } }
   curl(.02f); { float k=(kind?.035f:.016f)*dt*4; calm(u,k);calm(v,k);calm(w,k); }
   { float st=(kind?.30f*expf(-tt/20):.42f*expf(-tt/20))*dt+.006f*dt; 
   #pragma omp parallel for
   for(int i=0;i<N*N*N;i++){ float m=cl(d[i]*4,0,1); u[i]+=ex[i]*st*m; v[i]+=ey[i]*st*m; w[i]+=ez[i]*st*m; } }
   grow=kind?.13f*expf(-tt/12):.27f*expf(-tt/10)+.010f*expf(-tt/40);
   float drag=expf(-(kind?.030f:.040f)*dt);
   #pragma omp parallel for
   for(int i=0;i<N*N*N;i++){ u[i]*=drag;v[i]*=drag;w[i]*=drag; if(kind) v[i]-=.020f*d[i]*dt; }
   project(kind); G ou=u,ov=v,ow=w; memcpy(cx,u,N*N*N*4);memcpy(cy,v,N*N*N*4);memcpy(cz,w,N*N*N*4);
   G su=cx,sv=cy,sw=cz; // each with the speeds as they were
   u=su;v=sv;w=sw; adv(ou,dt,1);adv(ov,dt,1);adv(ow,dt,1); cx=u;cy=v;cz=w; u=ou;v=ov;w=ow;
   adv(d,dt,1);
   // thin edges go first: it dissolves from outside in
   float er=(.0012f+.0040f*T*T)*dt, k=expf(-(.010f*(1+2*T)+.33f*grow)*dt);
   #pragma omp parallel for
   for(int z=0;z<N;z++)for(int y=0;y<N;y++)for(int x=0;x<N;x++){ int i=I(x,y,z); float e=fmaxf(fabsf(x-C),fmaxf(fabsf(y-C),fabsf(z-C)))/C; d[i]=fmaxf(d[i]*k-er,0)*(1-.35f*cl((e-.84f)/.14f,0,1)); if(e>.985f&&!(kind&&y<4))d[i]=0; } }
  // the light that gets to each cell from the six sides
  float K=.17f; for(int s=0;s<6;s++){ G l=L[s];
   #pragma omp parallel for
   for(int A=0;A<N;A++)for(int B=0;B<N;B++){ float od=0; for(int m=0;m<N;m++){ int k=(s&1)?m:N-1-m; int i=s<2?I(k,A,B):s<4?I(A,k,B):I(A,B,k); od+=d[i]*K*.9f; l[i]=.74f*expf(-od)+.26f*expf(-od*.22f); od+=d[i]*K*.9f; } } }
  // seen from +z (the eye), right +x, up +y
  #pragma omp parallel for
  for(int y=0;y<N;y++)for(int x=0;x<N;x++){ float Tr=1,o[6]={0},fx=0,fy=0; for(int z=N-1;z>=0;z--){ int i=I(x,y,z); if(d[i]<=0)continue; float al=1-expf(-d[i]*K*1.35f),ww=Tr*al; for(int s=0;s<6;s++)o[s]+=ww*(s==4?L[4][i]*.35f+.65f*expf(-.0f)*(.35f+.65f*L[4][i]):L[s][i]); fx+=ww*u[i];fy+=ww*v[i]; Tr*=1-al; } float A=1-Tr; float*p=img+(y*N+x)*9; for(int s=0;s<6;s++)p[s]=A>1e-4f?o[s]/A:.5f; p[6]=A; p[7]=A>1e-4f?fx/A:0; p[8]=A>1e-4f?fy/A:0; }
  fwrite(img,4,N*N*9,f); if(fr%8==0){ float m=0; for(int i=0;i<N*N;i++)m=fmaxf(m,img[i*9+6]); fprintf(stderr,"%d:%.2f ",fr,m);} }
 fclose(f); return 0; }
