def runStep(String command) {
    if (isUnix()) {
        sh command
    } else {
        bat command
    }
}

pipeline {
    agent any

    options {
        timestamps()
        disableConcurrentBuilds()
        buildDiscarder(logRotator(numToKeepStr: '20'))
    }

    environment {
        DOTNET_CLI_TELEMETRY_OPTOUT = '1'
        DOTNET_NOLOGO               = '1'

        IMAGE_NAME      = 'flowershop-server'
        DEPLOYMENT_NAME = 'flowershop-server'
        CONTAINER_NAME  = 'server'

        IMAGE_TAG = "${env.BUILD_NUMBER}"
    }

    stages {
        stage('Checkout') {
            steps {
                checkout scm
                runStep 'git rev-parse --abbrev-ref HEAD'
                runStep 'git log -1 --pretty=format:"%h %an %ad %s"'
            }
        }

        stage('Restore') {
            steps {
                runStep 'dotnet restore ClientServer.sln'
            }
        }

        stage('Build') {
            steps {
                runStep 'dotnet build ClientServer.sln --configuration Release --no-restore'
            }
        }

        stage('Test') {
            steps {
                runStep 'dotnet test Tests/Tests.csproj --configuration Release --no-build ' +
                        '--logger "trx;LogFileName=unit-tests.trx" ' +
                        '--filter "FullyQualifiedName!~FlowerShopTests"'
            }
            post {
                always {
                    junit allowEmptyResults: true, testResults: 'Tests/TestResults/*.trx'
                }
            }
        }

        stage('Package') {
            steps {
                runStep "docker build -f Servrrer/Dockerfile -t ${env.IMAGE_NAME}:${env.IMAGE_TAG} ."
                runStep "docker image inspect ${env.IMAGE_NAME}:${env.IMAGE_TAG} --format \"{{.Id}} {{.Created}} {{.Size}}\""
                runStep "docker images ${env.IMAGE_NAME}"
            }
        }

        stage('Deploy') {
            steps {
                runStep 'kubectl cluster-info'
                runStep 'kubectl config current-context'

                script {
                    def context = isUnix()
                        ? sh(script: 'kubectl config current-context', returnStdout: true).trim()
                        : bat(script: 'kubectl config current-context', returnStdout: true).trim()
                    if (context == 'minikube') {
                        runStep "minikube image load ${env.IMAGE_NAME}:${env.IMAGE_TAG}"
                    }
                }

                runStep "kubectl set image deployment/${env.DEPLOYMENT_NAME} " +
                        "${env.CONTAINER_NAME}=${env.IMAGE_NAME}:${env.IMAGE_TAG}"

                runStep "kubectl rollout status deployment/${env.DEPLOYMENT_NAME} --timeout=180s"

                runStep 'kubectl get deployments'
                runStep 'kubectl get pods -l app=flowershop-server'
                runStep "kubectl describe deployment ${env.DEPLOYMENT_NAME}"

                script {
                    if (isUnix()) {
                        sh 'bash scripts/cicd-verify.sh'
                    } else {
                        bat 'powershell -NoProfile -ExecutionPolicy Bypass -File scripts\\cicd-verify.ps1'
                    }
                }
            }
        }
    }

    post {
        success {
            echo "Pipeline успешно завершён. Развёрнут образ ${env.IMAGE_NAME}:${env.IMAGE_TAG} (сборка №${env.BUILD_NUMBER})."
        }
        failure {
            echo "Pipeline завершён с ошибкой. Развёртывание не выполнено (или откатилось) — см. Console Output."
        }
    }
}
